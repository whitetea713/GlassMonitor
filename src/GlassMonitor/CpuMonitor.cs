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
        IntPtr query;
        IntPtr[] nominal, ratio;
        double cpuGHz = double.NaN, gpuGHz = double.NaN;
        double Counter(IntPtr h)
        {
            CounterValue v;
            if (h == IntPtr.Zero || PdhGetFormattedCounterValue(h, 0x8200, IntPtr.Zero, out v) != 0 || v.status > 1)
                return double.NaN;
            return v.number;
        }

        void InitClocks()
        {
            if (PdhOpenQueryW(null, IntPtr.Zero, out query) != 0)
                return;
            int count = bars.Length;
            nominal = new IntPtr[count];
            ratio = new IntPtr[count];
            for (int i = 0; i < count; i++)
            {
                string root = bars[i].Root(); // Idle time stays valid when Windows rejects a near-zero busy interval.
                bars[i].useIdle = PdhAddEnglishCounterW(query, root + "% Idle Time", IntPtr.Zero, out bars[i].counter) == 0;
                if (!bars[i].useIdle)
                    PdhAddEnglishCounterW(query, root + "% Processor Time", IntPtr.Zero, out bars[i].counter);
                PdhAddEnglishCounterW(query, root + "Processor Frequency", IntPtr.Zero, out nominal[i]);
                PdhAddEnglishCounterW(query, root + "% Processor Performance", IntPtr.Zero, out ratio[i]);
            }

            PdhCollectQueryData(query);
        }

        void Clocks()
        {
            cpuGHz = gpuGHz = double.NaN;
            if (!clocksReady)
                return;
            if (query == IntPtr.Zero || PdhCollectQueryData(query) != 0)
            {
                foreach (var b in bars)
                    b.load = double.NaN;
                BarText();
                return;
            }

            double totalGHz = 0;
            int count = 0;
            for (int i = 0; i < nominal.Length; i++)
            {
                double usage = Counter(bars[i].counter);
                Sample(bars[i], bars[i].useIdle ? 100 - usage : usage);
                double ghz = Counter(nominal[i]) * Counter(ratio[i]) / 100000;
                if (ghz > 0 && ghz < 9)
                {
                    totalGHz += ghz;
                    count++;
                }
            }

            if (count > 0)
                cpuGHz = totalGHz / count;
            BarText();
        }
    }
}
