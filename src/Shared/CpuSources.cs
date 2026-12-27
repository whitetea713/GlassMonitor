using System;

namespace GlassMonitor
{
    // v1 instance numbers for a single CPU socket. Never reinterpret a published ID.
    internal sealed class CpuSource
    {
        public readonly ushort Id;
        public readonly string Hardware, Name;
        public readonly Metric Metric;
        public readonly Unit Unit;

        CpuSource(ushort id, string hardware, string name, Metric metric, Unit unit)
        {
            Id = id;
            Hardware = hardware;
            Name = name;
            Metric = metric;
            Unit = unit;
        }

        internal static readonly CpuSource[] Known = {
            new CpuSource(1, "/intelcpu/0", "CPU Package", Metric.CpuTemperature, Unit.Celsius),
            new CpuSource(2, "/intelcpu/0", "CPU Package", Metric.CpuPower, Unit.Watts),
            new CpuSource(3, "/amdcpu/0", "Core (Tctl/Tdie)", Metric.CpuTemperature, Unit.Celsius),
            new CpuSource(4, "/amdcpu/0", "Core (Tdie)", Metric.CpuTemperature, Unit.Celsius),
            new CpuSource(5, "/amdcpu/0", "Package", Metric.CpuPower, Unit.Watts),
            new CpuSource(6, "/amdcpu/0", "Core (SVI2 TFN)", Metric.CpuVoltage, Unit.Volts)
        };

        public bool Plausible(double value)
        {
            if (Unit == Unit.Celsius) return value > 0 && value <= 150;
            if (Unit == Unit.Watts) return value > 0 && value <= 1500;
            return BoardSlots.ValidCore(value);
        }

        public static CpuSource Identify(string hardware, string name, Unit unit)
        {
            foreach (var source in Known)
                if (source.Hardware == hardware && source.Name == name && source.Unit == unit)
                    return source;
            return null;
        }

        public SensorEntry Sample(double? value, bool updated, DateTime utc)
        {
            var status = !value.HasValue || !Plausible(value.Value) ? Status.Unavailable :
                         updated ? Status.Valid : Status.Stale;
            return new SensorEntry(Metric, Id, new Reading(value ?? double.NaN, Unit, Source.SensorHost, utc, status));
        }

        // Never combine different packages, ambiguous names, or non-live samples.
        public static Reading Resolve(SensorSnapshot snapshot, Metric metric, Reading basic, DateTime now)
        {
            string hardware = null;
            CpuSource selected = null;
            foreach (var entry in snapshot.Entries)
            {
                foreach (var source in Known)
                {
                    if (entry.Instance != source.Id || entry.Metric != source.Metric) continue;
                    if (hardware != null && hardware != source.Hardware) return basic.At(now);
                    hardware = source.Hardware;
                    if (source.Metric != metric) continue;
                    if (selected != null || entry.Reading.Source != Source.SensorHost ||
                        !source.Plausible(entry.Reading.Value)) return basic.At(now);
                    selected = source;
                }
            }
            return selected == null ? basic.At(now) : snapshot.Resolve(metric, selected.Id, basic, now);
        }
    }
}
