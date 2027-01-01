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

        // A derived display reference, never a direct sensor name or a measured rail.
        internal static readonly CpuSource IntelCode = new CpuSource(13, "/intelcpu/0",
            "Intel PERF_STATUS max per-core reference", Metric.CpuVoltage, Unit.Volts);

        internal static readonly CpuSource[] Known = {
            new CpuSource(1, "/intelcpu/0", "CPU Package", Metric.CpuTemperature, Unit.Celsius),
            new CpuSource(2, "/intelcpu/0", "CPU Package", Metric.CpuPower, Unit.Watts),
            new CpuSource(3, "/amdcpu/0", "Core (Tctl/Tdie)", Metric.CpuTemperature, Unit.Celsius),
            new CpuSource(4, "/amdcpu/0", "Core (Tdie)", Metric.CpuTemperature, Unit.Celsius),
            new CpuSource(5, "/amdcpu/0", "Package", Metric.CpuPower, Unit.Watts),
            new CpuSource(6, "/amdcpu/0", "Core (SVI2 TFN)", Metric.CpuVoltage, Unit.Volts),
            // 7..9 remain reserved for measured motherboard Vcore. Accept only
            // explicit CPU rail telemetry for these slots, never a per-core VID or SoC rail.
            new CpuSource(10, "/amdcpu/0", "Core (SVI3 TFN)", Metric.CpuVoltage, Unit.Volts),
            new CpuSource(11, "/amdcpu/0", "CPU VDDCR_VDD Voltage (SVI3 TFN)", Metric.CpuVoltage, Unit.Volts),
            // LHM 0.9.6 Ryzen SMU PM table: VDDCR, distinct from VDDCR SoC and VDD Misc.
            new CpuSource(12, "/amdcpu/0", "VDDCR", Metric.CpuVoltage, Unit.Volts),
            IntelCode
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
                if (source != IntelCode && source.Hardware == hardware && source.Name == name && source.Unit == unit)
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
            bool ignored;
            return Resolve(snapshot, metric, basic, now, out ignored);
        }

        public static Reading Resolve(SensorSnapshot snapshot, Metric metric, Reading basic, DateTime now, out bool reference)
        {
            reference = false;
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
            if (selected == null) return basic.At(now);
            if (selected == IntelCode)
            {
                // A well-formed host emits only one voltage. Never let a
                // redundant reference hide an independent board reading.
                foreach (var e in snapshot.Entries)
                    if (e.Metric == Metric.CpuVoltage && e.Instance != selected.Id && e.Reading.At(now).Valid)
                        return basic.At(now);
            }
            var reading = snapshot.Resolve(metric, selected.Id, basic, now);
            reference = selected == IntelCode && reading.Valid && reading.Source == Source.SensorHost;
            return reading;
        }
    }
}
