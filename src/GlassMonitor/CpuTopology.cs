using System;
using System.Runtime.InteropServices;
using System.Collections.Generic;

namespace GlassMonitor
{
    internal sealed class ProcessorInfo
    {
        public int group, lp, core = -1, level = -1;
        public string tag = "";

        public string Root()
        {
            return @"\Processor Information(" + group + "," + lp + @")\";
        }
    }

    internal static class CpuTopology
    {
        [DllImport("kernel32.dll")]
        static extern bool GetSystemCpuSetInformation([Out] byte[] data, int capacity, out int size, IntPtr process, uint flags);
        [DllImport("kernel32.dll")]
        static extern bool GetLogicalProcessorInformationEx(int kind, [Out] byte[] data, ref int size);
        [DllImport("kernel32.dll")]
        static extern ushort GetActiveProcessorGroupCount();
        [DllImport("kernel32.dll")]
        internal static extern uint GetActiveProcessorCount(ushort group);
        static int Key(int group, int index)
        {
            return group * 64 + index;
        }

        internal static ProcessorInfo[] Inventory(out bool multipleGroups)
        {
            multipleGroups = false;
            var items = new System.Collections.Generic.Dictionary<int, ProcessorInfo>();
            try
            {
                int n = GetActiveProcessorGroupCount();
                multipleGroups = n > 1;
                for (ushort g = 0; g < n; g++)
                    for (int j = 0; j < GetActiveProcessorCount(g); j++)
                        items.Add(Key(g, j), new ProcessorInfo { group = g, lp = j });
            }
            catch
            {
            }

            if (items.Count == 0)
                for (int j = 0; j < Environment.ProcessorCount; j++)
                    items[j] = new ProcessorInfo
                    {
                        lp = j
                    };
            var masks = new System.Collections.Generic.Dictionary<int, int>();
            var levels = new System.Collections.Generic.Dictionary<int, int>();
            try
            {
                int bytes = 0;
                GetLogicalProcessorInformationEx(0, null, ref bytes);
                byte[] data = new byte[bytes];
                int ordinal = 0;
                if (bytes > 0 && GetLogicalProcessorInformationEx(0, data, ref bytes))
                {
                    for (int p = 0; p + 32 <= bytes;)
                    {
                        int len = BitConverter.ToInt32(data, p + 4), count = BitConverter.ToUInt16(data, p + 30);
                        if (len < 32 + 16 * count || p + len > bytes || count == 0)
                            break;
                        for (int z = 0; z < count; z++)
                        {
                            int pos = p + 32 + 16 * z;
                            ulong bits = BitConverter.ToUInt64(data, pos);
                            int g = BitConverter.ToUInt16(data, pos + 8);
                            for (int i = 0; i < 64; i++)
                                if ((bits & (1UL << i)) != 0)
                                {
                                    int id = Key(g, i);
                                    masks.Add(id, ordinal);
                                    levels.Add(id, data[p + 9]);
                                }
                        }

                        p += len;
                        ordinal++;
                    }
                }
            }
            catch
            {
                masks.Clear();
                levels.Clear();
            }

            var cores = new System.Collections.Generic.Dictionary<int, int>();
            var grades = new System.Collections.Generic.Dictionary<int, int>();
            try
            {
                int bytes;
                GetSystemCpuSetInformation(null, 0, out bytes, IntPtr.Zero, 0);
                byte[] data = new byte[bytes];
                if (bytes > 0 && GetSystemCpuSetInformation(data, bytes, out bytes, IntPtr.Zero, 0))
                {
                    for (int p = 0; p + 20 <= bytes;)
                    {
                        int len = BitConverter.ToInt32(data, p);
                        if (len < 20 || p + len > bytes)
                            break;
                        if (BitConverter.ToInt32(data, p + 4) == 0)
                        {
                            int id = Key(BitConverter.ToUInt16(data, p + 12), data[p + 14]);
                            cores.Add(id, data[p + 15]);
                            grades.Add(id, data[p + 18]);
                        }

                        p += len;
                    }
                }
            }
            catch
            {
                cores.Clear();
                grades.Clear();
            }

            bool validMask = masks.Count == items.Count, validSet = cores.Count == items.Count, agree = true;
            foreach (int id in items.Keys)
            {
                validMask &= masks.ContainsKey(id);
                validSet &= cores.ContainsKey(id);
            }

            // The two APIs number cores differently. If both are present,
            // only use physical IDs when they describe the same sibling sets.
            bool known = !validSet || !validMask || SameCores(cores, masks);
            var siblings = new System.Collections.Generic.Dictionary<int, int>();
            foreach (var pair in items)
            {
                var b = pair.Value;
                int id = pair.Key;
                if (known && validSet)
                    b.core = cores[id];
                else if (known && validMask)
                    b.core = masks[id];
                if (validMask && validSet && levels[id] != grades[id])
                    agree = false;
                b.level = validMask ? levels[id] : validSet ? grades[id] : -1;
                if (b.core >= 0)
                {
                    int physical = b.group * 65536 + b.core;
                    if (siblings.ContainsKey(physical) && siblings[physical] != b.level)
                        agree = false;
                    siblings[physical] = b.level;
                }
            }

            var result = new System.Collections.Generic.List<ProcessorInfo>(items.Values).ToArray();
            Arrange(result, agree);
            return result;
        }

        internal static bool SameCores(Dictionary<int, int> cores, Dictionary<int, int> masks)
        {
            var byCore = new Dictionary<int, int>();
            var byMask = new Dictionary<int, int>();
            foreach (var pair in cores)
            {
                int core = (pair.Key / 64) * 65536 + pair.Value, mask = masks[pair.Key];
                int previous;
                if ((byCore.TryGetValue(core, out previous) && previous != mask) ||
                    (byMask.TryGetValue(mask, out previous) && previous != core)) return false;
                byCore[core] = mask;
                byMask[mask] = core;
            }
            return true;
        }

        internal static void Arrange(ProcessorInfo[] rows, bool reliable)
        {
            var classes = new System.Collections.Generic.SortedSet<int>();
            foreach (var b in rows)
            {
                classes.Add(b.level);
                if (b.level < 0)
                    reliable = false;
            }

            foreach (var b in rows)
            {
                if (!reliable)
                    b.level = -1;
                b.tag = "";
                if (reliable && classes.Count == 2)
                {
                    bool fast = b.level == classes.Max;
                    b.tag = fast ? "P" : "E";
                }
                else if (reliable && classes.Count > 2)
                {
                    b.tag = "C" + b.level;
                }
            }

            Array.Sort(rows, delegate (ProcessorInfo a, ProcessorInfo b)
            {
                int d = b.level.CompareTo(a.level);
                if (d == 0)
                    d = a.group.CompareTo(b.group);
                if (d == 0)
                    d = a.core.CompareTo(b.core);
                return d == 0 ? a.lp.CompareTo(b.lp) : d;
            });
        }
    }
}
