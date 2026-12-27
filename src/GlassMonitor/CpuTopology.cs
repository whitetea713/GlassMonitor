using System;
using System.Windows;
using System.Windows.Media;
using System.Runtime.InteropServices;

namespace GlassMonitor
{
    internal partial class Glass : Window
    {
        [DllImport("kernel32.dll")]
        static extern bool GetSystemCpuSetInformation([Out] byte[] data, int capacity, out int size, IntPtr process, uint flags);
        [DllImport("kernel32.dll")]
        static extern bool GetLogicalProcessorInformationEx(int kind, [Out] byte[] data, ref int size);
        [DllImport("kernel32.dll")]
        static extern ushort GetActiveProcessorGroupCount();
        [DllImport("kernel32.dll")]
        static extern uint GetActiveProcessorCount(ushort group);
        class ThreadBar
        {
            public int group, lp, core = -1, level = -1;
            public string tag = "";
            public string Kind
            {
                get
                {
                    if (tag == "P") return UiLanguage.Text("性能核 · P-Core", "Performance core · P-Core");
                    if (tag == "E") return UiLanguage.Text("能效核 · E-Core", "Efficiency core · E-Core");
                    if (tag.Length > 0) return UiLanguage.Text("系统能效类 ", "Efficiency class ") + level;
                    return level < 0 ? UiLanguage.Text("未识别", "Unknown core type") : UiLanguage.Text("统一类型", "Uniform core type");
                }
            }
            public double load = double.NaN;
            public Rect box;
            public bool first;
            public RectangleGeometry fill;
            public string Id(int index)
            {
                return (multipleGroups ? group + ":" : "") + (index < 0 ? "—" : index.ToString());
            }

            public string Root()
            {
                return @"\Processor Information(" + group + "," + lp + @")\";
            }
        }

        static bool multipleGroups;
        ThreadBar[] bars = new ThreadBar[0];
        static int Key(int group, int index)
        {
            return group * 64 + index;
        }

        static ThreadBar[] Inventory()
        {
            var items = new System.Collections.Generic.Dictionary<int, ThreadBar>();
            try
            {
                int n = GetActiveProcessorGroupCount();
                multipleGroups = n > 1;
                for (ushort g = 0; g < n; g++)
                    for (int j = 0; j < GetActiveProcessorCount(g); j++)
                        items.Add(Key(g, j), new ThreadBar { group = g, lp = j });
            }
            catch
            {
            }

            if (items.Count == 0)
                for (int j = 0; j < Environment.ProcessorCount; j++)
                    items[j] = new ThreadBar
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

            var siblings = new System.Collections.Generic.Dictionary<int, int>();
            foreach (var pair in items)
            {
                var b = pair.Value;
                int id = pair.Key;
                if (validSet)
                    b.core = cores[id];
                else if (validMask)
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

            var result = new System.Collections.Generic.List<ThreadBar>(items.Values).ToArray();
            Arrange(result, agree);
            return result;
        }

        static void Arrange(ThreadBar[] rows, bool reliable)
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

            Array.Sort(rows, delegate (ThreadBar a, ThreadBar b)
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
