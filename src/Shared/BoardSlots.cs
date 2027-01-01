using System;

namespace GlassMonitor
{
    // v1 already has voltage and RPM records. Slot numbers describe headers, not raw chip indexes.
    internal static class BoardSlots
    {
        public const ushort Vcore = 7;
        public const int Stride = 1000;
        static readonly string[] Labels = { "", "CPU", "OPT", "CASE", "AIO", "PUMP", "W_P" };
        // v1 extensions. Old clients reject these slots, not the surrounding sensor frame.
        static readonly string[] SystemLabels = { "LEFT", "MID", "RIGHT", "SYS", "PSU", "SSD", "AUX", "GPU", "CPU", "MEM" };

        public static bool IsPump(int slot) { return slot >= 401 && slot < 700 && slot % 100 != 0; }
        public static bool IsGpuFan(int slot) { return slot >= 871 && slot <= 879; }
        public static bool IsSystemFan(int slot)
        {
            return (slot >= 701 && slot < 800) ||
                (slot >= 801 && slot < 800 + SystemLabels.Length * 10 && slot % 10 != 0);
        }

        // Conservative display range. A full-scale 8-bit, 8 mV ADC can return 2.040 V.
        public static bool ValidCore(double volts) { return volts >= 0.2 && volts < 2; }

        public static int Header(ushort instance)
        {
            int slot = instance % Stride;
            if (instance / Stride > 2) return 0;
            bool header = slot / 100 > 0 && slot / 100 < Labels.Length && slot % 100 != 0;
            return header || IsSystemFan(slot) ? slot : 0;
        }

        public static string Label(int slot)
        {
            if (slot >= 701 && slot < 800) return "FAN" + (slot - 700);
            int number = slot >= 800 ? slot % 10 : slot % 100;
            string label = slot >= 800 ? SystemLabels[(slot - 800) / 10] : Labels[slot / 100];
            return number <= 1 ? label : label + number;
        }

        public static double Voltage(SensorSnapshot snapshot, Metric metric, int pci, DateTime utc)
        {
            double result = double.NaN;
            foreach (var entry in snapshot.Entries)
            {
                if (entry.Metric != metric || entry.Reading.Source != Source.SensorHost ||
                    entry.Reading.Unit != Unit.Volts || !entry.Reading.At(utc).Valid) continue;
                if (metric == Metric.CpuVoltage ? entry.Instance < Vcore || entry.Instance > Vcore + 2 :
                    metric != Metric.GpuVoltage || pci < 0 || entry.Instance != pci) continue;
                double n = entry.Reading.Value;
                if (!ValidCore(n) || !double.IsNaN(result)) return double.NaN;
                result = n;
            }
            return result;
        }
    }
}
