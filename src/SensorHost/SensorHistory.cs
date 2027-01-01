using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace GlassMonitor
{
    // Owned by the sensor loop. No file, IPC write or formatting on an ordinary tick.
    internal sealed class SensorHistory
    {
        internal struct Extra
        {
            public double? MaxCoreC, MinCodeV, MaxCodeV;
            public int CodeCount;
            public int? Margin;

            // The scalar CPU Core has no core affinity. Keep only independent,
            // freshly updated per-core PERF_STATUS samples, never publish as Vcore.
            public void Observe(int index, bool temperature, bool voltage, string name, double value, bool fresh)
            {
                if (!fresh) return;
                if (temperature && name == "Core Max" && value > 0 && value <= 150)
                    MaxCoreC = value;
                if (!voltage || index <= 0 || !BoardSlots.ValidCore(value)) return;
                if (!MinCodeV.HasValue || value < MinCodeV.Value) MinCodeV = value;
                if (!MaxCodeV.HasValue || value > MaxCodeV.Value) MaxCodeV = value;
                CodeCount++;
            }
        }

        struct Point
        {
            public DateTime Utc;
            public double? Temp, Power, Volts;
            public int VoltageId, Thermal, BoardRpmCount;
            public Extra Extra;
        }
        readonly Point[] data = new Point[60];
        int head, count;

        public void Add(DateTime utc, List<SensorEntry> entries, Extra extra, int flags)
        {
            if (count != 0)
            {
                DateTime prior = data[(head + data.Length - 1) % data.Length].Utc;
                if (utc <= prior || (utc - prior).TotalSeconds >= 60) head = count = 0;
            }
            var p = new Point { Utc = utc, Extra = extra, Thermal = flags };
            int temperatures = 0, powers = 0, volts = 0;
            foreach (var item in entries)
            {
                Reading r = item.Reading;
                if (r.Source != Source.SensorHost || !r.Valid || r.TimestampUtc != utc) continue;
                if (item.Metric == Metric.CpuTemperature && r.Unit == Unit.Celsius)
                {
                    temperatures++;
                    p.Temp = r.Value;
                }
                if (item.Metric == Metric.CpuPower && r.Unit == Unit.Watts)
                {
                    powers++;
                    p.Power = r.Value;
                }
                if (item.Metric == Metric.CpuVoltage && r.Unit == Unit.Volts && BoardSlots.ValidCore(r.Value))
                {
                    volts++;
                    p.VoltageId = item.Instance;
                    p.Volts = r.Value;
                }
                if (item.Metric == Metric.FanSpeed && r.Unit == Unit.Rpm) p.BoardRpmCount++;
            }
            if (temperatures != 1) p.Temp = null;
            if (powers != 1) p.Power = null;
            if (volts != 1) p.Volts = null;
            data[head] = p;
            head = (head + 1) % data.Length;
            if (count < data.Length) count++;
        }

        static string Number(double? n, string fmt)
        {
            return n.HasValue ? n.Value.ToString(fmt, CultureInfo.InvariantCulture) : "-";
        }

        public string Report(DateTime utc, string reason)
        {
            var lines = new StringBuilder(4500);
            int valid = 0, samples = 0, known = 0, active = 0, latched = 0, zero = 0, powerCount = 0;
            double sum = 0, peak = 0, min = double.MaxValue, totalW = 0, peakW = 0;
            for (int i = count; i > 0; i--)
            {
                var p = data[(head + data.Length - i) % data.Length];
                if (p.Utc > utc || (utc - p.Utc).TotalSeconds >= 60) continue;
                samples++;
                if (p.Temp.HasValue)
                {
                    valid++;
                    sum += p.Temp.Value;
                    peak = Math.Max(peak, p.Temp.Value);
                    min = Math.Min(min, p.Temp.Value);
                }
                if (p.Power.HasValue)
                {
                    powerCount++;
                    totalW += p.Power.Value;
                    peakW = Math.Max(peakW, p.Power.Value);
                }
                if (p.Thermal >= 0)
                {
                    known++;
                    if (p.Extra.Margin == 0) zero++;
                    active += p.Thermal & 1;
                    latched += (p.Thermal >> 1) & 1;
                }
                lines.Append(p.Utc.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture))
                    .Append(' ').Append(Number(p.Temp, "0.#")).Append(' ').Append(Number(p.Extra.MaxCoreC, "0.#"))
                    .Append(' ').Append(Number(p.Power, "0.##")).Append(' ').Append(Number(p.Volts, "0.000"))
                    .Append(' ').Append(p.Volts.HasValue ? p.VoltageId.ToString(CultureInfo.InvariantCulture) : "-")
                    .Append(' ').Append(p.Extra.CodeCount).Append(' ').Append(Number(p.Extra.MinCodeV, "0.000"))
                    .Append(' ').Append(Number(p.Extra.MaxCodeV, "0.000")).Append(' ').Append(p.BoardRpmCount)
                    .Append(' ').Append(p.Thermal < 0 ? "? ?" :
                        ((p.Thermal & 1) != 0 ? "1 " : "0 ") + ((p.Thermal & 2) != 0 ? "1" : "0"))
                    .Append(' ').AppendLine(p.Thermal < 0 ? "?" : Number(p.Extra.Margin, "0"));
            }
            var b = new StringBuilder(5500);
            b.AppendLine("[SensorHost history 60s] UTC, real samples only, no gap filling");
            b.Append("samples=").Append(samples).Append(" validC=").Append(valid)
                .Append(" min/mean/maxC=").Append(valid == 0 ? "-" :
                    Number(min, "0.#") + "/" + Number(sum / valid, "0.##") + "/" + Number(peak, "0.#"))
                .Append(" validW=").Append(powerCount).Append(" mean/maxW=").AppendLine(powerCount == 0 ? "-" :
                    Number(totalW / powerCount, "0.##") + "/" + Number(peakW, "0.##"));
            b.Append("Intel package thermal throttling: activeSamples=").Append(active)
                .Append(" knownSamples=").Append(known).Append(" unknownSamples=").Append(samples - known)
                .Append(" stickySamples=").Append(latched).Append(" zeroMarginSamples=").Append(zero).Append(" latest=").AppendLine(reason);
            b.AppendLine("Now=thermal status, Margin_C=package DTS headroom. Both sampled separately after temperature. Sticky=since last reset/clear, may predate window. ?=unknown. Counts are not durations or events.");
            b.AppendLine("Vsrc: 6/10/11=AMD SVI, 12=AMD SMU, 7/8/9=board library/shared/vendor, 13=Intel PERF_STATUS max per-core reference in V (not measured Vcore).");
            b.AppendLine("UTC CPU_C CoreMax_C Pkg_W CPU_V Vsrc IntelN CodeMin_V CodeMax_V BoardRPMs Now Sticky Margin_C");
            return b.Append(lines).ToString();
        }
    }
}
