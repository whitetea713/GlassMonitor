using System;

namespace GlassMonitor
{
    // v1 already has voltage and RPM records. Slot numbers describe headers, not raw chip indexes.
    internal static class BoardSlots
    {
        public const ushort Vcore = 7;
        public const int Stride = 1000;
        static readonly string[] Labels = { "", "CPU", "OPT", "CASE", "AIO", "PUMP", "W_P" };

        // Conservative display range. A full-scale 8-bit, 8 mV ADC can return 2.040 V.
        public static bool ValidCore(double volts) { return volts >= 0.2 && volts < 2; }

        public static int Header(ushort instance)
        {
            int slot = instance % Stride;
            return instance / Stride <= 2 && slot / 100 > 0 && slot / 100 < Labels.Length && slot % 100 != 0 ? slot : 0;
        }

        public static string Label(int slot)
        {
            return Labels[slot / 100] + (slot % 100 == 1 ? "" : (slot % 100).ToString());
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
