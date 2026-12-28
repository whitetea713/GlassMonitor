using System;
using System.Windows;
using System.Runtime.InteropServices;

namespace GlassMonitor
{
    internal partial class Glass : Window
    {
        [DllImport("kernel32")]
        static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
        [DllImport("kernel32")]
        static extern bool GlobalMemoryStatusEx([In, Out] long[] data);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        static extern uint PdhOpenQueryW(string src, IntPtr u, out IntPtr query);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        static extern uint PdhAddEnglishCounterW(IntPtr q, string path, IntPtr u, out IntPtr c);
        [DllImport("pdh.dll")]
        static extern uint PdhCollectQueryData(IntPtr q);
        [DllImport("pdh.dll")]
        static extern uint PdhCloseQuery(IntPtr q);
        [StructLayout(LayoutKind.Explicit)]
        struct CounterValue
        {
            [FieldOffset(0)]
            public uint status;
            [FieldOffset(8)]
            public double number;
        }

        [DllImport("pdh.dll")]
        static extern uint PdhGetFormattedCounterValue(IntPtr c, uint mode, IntPtr type, out CounterValue v);
        double cpuGHz = double.NaN, gpuGHz = double.NaN;
        readonly SystemCollector system = new SystemCollector();
        sealed class SystemCollector : ICollector<SystemSample>, IDisposable
        {
            long idle, total;
            IntPtr query;
            IntPtr[] nominal, ratio, cpuTime;
            bool[] useIdle;
            readonly long[] memory = new long[8];
            readonly object gate = new object ();
            bool disposed;
            volatile bool ready;
            double Counter(IntPtr h)
            {
                CounterValue v;
                if (h == IntPtr.Zero || PdhGetFormattedCounterValue(h, 0x8200, IntPtr.Zero, out v) != 0 || v.status > 1)
                    return double.NaN;
                return v.number;
            }

            public void Initialize(string[] roots)
            {
                lock (gate)
                {
                    if (disposed)
                        return;
                    try
                    {
                        if (PdhOpenQueryW(null, IntPtr.Zero, out query) != 0)
                            return;
                        nominal = new IntPtr[roots.Length];
                        ratio = new IntPtr[roots.Length];
                        cpuTime = new IntPtr[roots.Length];
                        useIdle = new bool[roots.Length];
                        for (int i = 0; i < roots.Length; i++)
                        {
                            string root = roots[i];
                            useIdle[i] = PdhAddEnglishCounterW(query, root + "% Idle Time", IntPtr.Zero, out cpuTime[i]) == 0;
                            if (!useIdle[i])
                                PdhAddEnglishCounterW(query, root + "% Processor Time", IntPtr.Zero, out cpuTime[i]);
                            PdhAddEnglishCounterW(query, root + "Processor Frequency", IntPtr.Zero, out nominal[i]);
                            PdhAddEnglishCounterW(query, root + "% Processor Performance", IntPtr.Zero, out ratio[i]);
                        }

                        PdhCollectQueryData(query);
                        ready = true;
                    }
                    catch
                    {
                        Dispose();
                    }
                }
            }

            public void Dispose()
            {
                lock (gate)
                {
                    disposed = true;
                    ready = false;
                    if (query != IntPtr.Zero)
                        PdhCloseQuery(query);
                    query = IntPtr.Zero;
                }
            }

            static double AllGroups(Reading[] readings, uint active)
            {
                if (readings == null || readings.Length != active || active == 0) return double.NaN;
                double sum = 0;
                foreach (var reading in readings)
                {
                    if (!reading.Valid) return double.NaN;
                    sum += reading.Value;
                }
                return sum / active;
            }

            // Dispatcher owns Collect and Dispose. Initialize publishes handles via ready.
            public SystemSample Collect(DateTime utc)
            {
                var sample = new SystemSample();
                long i, k, u;
                double load = double.NaN;
                if (!multipleGroups && GetSystemTimes(out i, out k, out u))
                {
                    if (total > 0 && k + u > total && i >= idle)
                        load = Math.Max(0, Math.Min(100, 100 - 100.0 * (i - idle) / (k + u - total)));
                    idle = i;
                    total = k + u;
                }

                sample.Cpu = new Reading(load, Unit.Percent, Source.Windows, utc);
                memory[0] = 64;
                bool ok = GlobalMemoryStatusEx(memory) && memory[1] > 0 && memory[2] >= 0 && memory[2] <= memory[1];
                sample.MemoryUsed = new Reading(ok ? (memory[1] - memory[2]) / 1073741824.0 : double.NaN, Unit.GiB, Source.Windows, utc);
                sample.MemoryTotal = new Reading(ok ? memory[1] / 1073741824.0 : double.NaN, Unit.GiB, Source.Windows, utc);
                double totalGHz = 0;
                int count = 0;
                if (ready && PdhCollectQueryData(query) == 0)
                {
                    sample.Processors = new Reading[cpuTime.Length];
                    for (int j = 0; j < cpuTime.Length; j++)
                    {
                        double usage = Counter(cpuTime[j]);
                        if (useIdle[j])
                            usage = 100 - usage;
                        sample.Processors[j] = new Reading(Math.Max(0, Math.Min(100, usage)), Unit.Percent, Source.Pdh, utc);
                        double ghz = Counter(nominal[j]) * Counter(ratio[j]) / 100000;
                        if (ghz > 0 && ghz < 9)
                        {
                            totalGHz += ghz;
                            count++;
                        }
                    }
                }

                if (multipleGroups)
                    sample.Cpu = new Reading(AllGroups(sample.Processors, GetActiveProcessorCount(0xffff)), Unit.Percent, Source.Pdh, utc);
                sample.Clock = new Reading(count > 0 ? totalGHz / count : double.NaN, Unit.GHz, Source.Pdh, utc);
                return sample;
            }
        }
    }

    internal sealed class SystemSample
    {
        public Reading Cpu { get; set; }
        public Reading Clock { get; set; }
        public Reading MemoryUsed { get; set; }
        public Reading MemoryTotal { get; set; }
        public Reading[] Processors { get; set; }
    }
}
