using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace GlassMonitor
{
    // One owner (the dispatcher). Only Apply advances time. Menu actions and GPU
    // callbacks can refresh a subset of the display without inventing a sample.
    internal sealed class WidgetState
    {
        readonly double[] cpu = new double[60], graphics = new double[60];
        public readonly ReadOnlyCollection<double> Cpu, Graphics;
        public readonly ReadOnlyCollection<Fan> Fans;
        public int Samples { get; private set; }
        public double Ram { get; private set; }
        public double RamMax { get; private set; }
        public double Vram { get; private set; }
        public double VramMax { get; private set; }
        public double CpuGHz { get; private set; }
        public double CpuTemperature { get; private set; }
        public double CpuPower { get; private set; }
        public double CpuVoltage { get; private set; }
        public bool CpuVoltageReference { get; private set; }
        public double GpuGHz { get; private set; }
        public double GpuTemperature { get; private set; }
        public double GpuPower { get; private set; }
        public double GpuVoltage { get; private set; }
        public bool Asleep { get; private set; } // raw device state, never delayed
        public GpuActivity Activity { get { return selected == null ? GpuActivity.Unknown : selected.Activity; } }
        public bool Resting { get { return Activity == GpuActivity.Sleeping || Activity == GpuActivity.Standby; } }
        public bool HasMobileLoad { get { return selected != null && selected.MobileDiscrete && Activity == GpuActivity.Active; } }
        public bool Integrated { get; private set; }
        public bool Unified { get; private set; }
        public bool Enhanced { get; private set; }
        public string GpuName { get; private set; }
        public bool HasGpu { get { return selected != null; } }
        GpuFrame selected;
        SystemSample system;

        // Copy numbers only on sample ticks. A mutable GPU frame can change between ticks.
        internal struct HistoryPoint
        {
            public DateTime Utc, SensorUtc, NvmlUtc;
            public double Load, GHz, CpuC, CpuW, GpuLoad, GpuC, GpuW, NvmlRpm;
            // The published host batch is immutable. Keep its bounded numeric
            // entries, never the mutable/filtered display fan list.
            public SensorSnapshot Board;
            public bool Integrated, HasGpu;
            public GpuActivity Activity;
        }
        readonly HistoryPoint[] recent = new HistoryPoint[60];
        int historyHead, historyCount;

        internal IEnumerable<HistoryPoint> History(DateTime now)
        {
            for (int i = historyCount; i > 0; i--)
            {
                var row = recent[(historyHead + recent.Length - i) % recent.Length];
                if (row.Utc <= now && (now - row.Utc).TotalSeconds < 60) yield return row;
            }
        }

        void Remember(MonitorSnapshot snapshot)
        {
            if (historyCount > 0 && snapshot.Utc <= recent[(historyHead + recent.Length - 1) % recent.Length].Utc)
                historyHead = historyCount = 0;
            var point = new HistoryPoint {
                Utc = snapshot.Utc, Load = system.Cpu.Valid ? system.Cpu.Value : double.NaN, GHz = CpuGHz,
                CpuC = CpuTemperature, CpuW = CpuPower, HasGpu = HasGpu, Integrated = Integrated, Activity = Activity,
                GpuLoad = graphics[59] >= 0 ? graphics[59] : double.NaN, GpuC = GpuTemperature, GpuW = GpuPower,
                NvmlRpm = GpuFan.speed, Board = snapshot.Sensors
            };
            if (snapshot.Sensors != null && snapshot.Sensors.Entries.Length > 0)
                point.SensorUtc = snapshot.Sensors.Entries[0].Reading.TimestampUtc;
            if (selected != null && !Asleep && selected.details != null)
                point.NvmlUtc = selected.details.Temperature.TimestampUtc;
            recent[historyHead] = point;
            historyHead = (historyHead + 1) % recent.Length;
            if (historyCount < recent.Length) historyCount++;
        }

        public WidgetState()
        {
            CpuGHz = CpuTemperature = CpuPower = CpuVoltage = double.NaN;
            GpuGHz = GpuTemperature = GpuPower = GpuVoltage = double.NaN;
            GpuName = "";
            cpu[59] = graphics[59] = -1;
            Cpu = Array.AsReadOnly(cpu);
            Graphics = Array.AsReadOnly(graphics);
            Fans = fans.AsReadOnly();
        }

        public double ProcessorLoad(int index)
        {
            if (system == null) return double.NaN;
            var reading = system.Processor(index);
            return reading.Valid ? Math.Min(100, Math.Max(0, reading.Value)) : double.NaN;
        }

        public void Apply(MonitorSnapshot snapshot)
        {
            system = snapshot.System;
            Array.Copy(cpu, 1, cpu, 0, 59);
            Array.Copy(graphics, 1, graphics, 0, 59);
            cpu[59] = system.Cpu.Valid ? system.Cpu.Value : -1;
            RamMax = system.MemoryTotal.Valid ? system.MemoryTotal.Value : 0;
            Ram = system.MemoryUsed.Valid ? system.MemoryUsed.Value : double.NaN;
            CpuGHz = system.Clock.Valid ? system.Clock.Value : double.NaN;
            RefreshSensors(snapshot.Gpu, snapshot.Sensors, snapshot.Utc);
            Remember(snapshot);
            Samples = Math.Min(60, Samples + 1);
        }

        static double EnhancedValue(SensorSnapshot frame, Metric metric, Unit unit, DateTime now)
        {
            var missing = new Reading(double.NaN, unit, Source.Windows, now);
            return CpuSource.Resolve(frame, metric, missing, now).Value;
        }

        public void RefreshSensors(GpuFrame gpu, SensorSnapshot frame, DateTime now)
        {
            if (Enhanced != (frame != null))
            {
                Enhanced = frame != null;
                boardFans.Clear();
                preferNamedHeaders = false;
                fans.RemoveAll(fan => fan != GpuFan);
                CpuTemperature = CpuPower = CpuVoltage = double.NaN;
                CpuVoltageReference = false;
            }
            if (frame != null)
            {
                CpuTemperature = EnhancedValue(frame, Metric.CpuTemperature, Unit.Celsius, now);
                CpuPower = EnhancedValue(frame, Metric.CpuPower, Unit.Watts, now);
                bool reference;
                CpuVoltage = CpuSource.Resolve(frame, Metric.CpuVoltage,
                    new Reading(double.NaN, Unit.Volts, Source.Windows, now), now, out reference).Value;
                CpuVoltageReference = reference;
                if (double.IsNaN(CpuVoltage))
                    CpuVoltage = BoardSlots.Voltage(frame, Metric.CpuVoltage, -1, now);
            }
            // Replay may supply an adapter directly, without a live selection callback.
            if (gpu != selected) SetAdapter(gpu);
            UpdateVideo(now, frame);
        }

        bool SetAdapter(GpuFrame gpu)
        {
            bool changed = !GpuSelection.Same(selected, gpu);
            if (changed || (gpu != null && selected != null && selected.card.Name != gpu.card.Name))
                GpuName = gpu == null ? "" : (gpu.card.Name ?? "").Replace("NVIDIA GeForce ", "");
            selected = gpu;
            Asleep = HasGpu && gpu.asleep;
            Integrated = HasGpu && gpu.card.Integrated;
            Unified = HasGpu && gpu.unified;
            if (changed)
            {
                fans.Remove(GpuFan);
                missingFanTicks = 0;
                for (int i = 0; i < graphics.Length; i++) graphics[i] = -1;
            }
            return changed;
        }

        // Adapter notifications may arrive between ticks. Keep the previous
        // readings for the same device, but never carry them to another one.
        public bool SelectGpu(GpuFrame gpu, DateTime utc)
        {
            bool changed = SetAdapter(gpu);
            if (changed) UpdateVideo(utc, null);
            if (Asleep || (gpu != null && gpu.MobileDiscrete && gpu.details == null))
                GpuFan.speed = GpuVoltage = GpuGHz = GpuTemperature = GpuPower = double.NaN;
            if (Asleep)
            {
                fans.Remove(GpuFan);
                VramMax = 0;
                graphics[59] = -1;
            }
            return changed;
        }

        void UpdateVideo(DateTime utc, SensorSnapshot snapshot)
        {
            var current = selected;
            graphics[59] = -1;
            GpuGHz = double.NaN;
            GpuTemperature = GpuPower = double.NaN;
            var details = current == null || current.asleep ? null : current.details;
            if (details != null)
            {
                GpuGHz = details.Clock.At(utc).Value;
                GpuTemperature = details.Temperature.At(utc).Value;
                GpuPower = details.Power.At(utc).Value;
            }
            UpdateFans(snapshot, utc, details);
            GpuVoltage = snapshot == null || current == null || current.power != 1 ? double.NaN :
                BoardSlots.Voltage(snapshot, Metric.GpuVoltage, current.VoltageKey, utc);
            VramMax = 0;
            Vram = 0;
            if (current == null || current.asleep)
                return;
            if (current.Usage.At(utc).Valid) graphics[59] = current.Usage.Value;
            if (current.Used.At(utc).Valid && current.Limit.At(utc).Valid && current.Limit.Value > 0)
            {
                Vram = current.Used.Value;
                VramMax = current.Limit.Value;
            }
        }

        internal sealed class Fan
        {
            public string name { get; set; }
            public double speed { get; set; }
            public ushort instance;
            public DateTime lastSeen;
        }

        readonly List<Fan> fans = new List<Fan>();
        int missingFanTicks;
        public readonly Fan GpuFan = new Fan { name = "GPU", speed = double.NaN };
        // Keep the physical order LEFT / MID / RIGHT, then CPU / GPU / SYS,
        // followed by auxiliary and numbered channels, even when one is missing.
        static int FanOrder(int slot)
        {
            if (slot < 700 || slot >= 800 && slot < 830) return slot;
            if (slot < 800) return slot + 300;
            if (slot >= 890) return slot + 20;
            if (slot >= 880) return slot - 50;
            if (slot >= 870) return slot - 30;
            return slot + 20;
        }
        readonly SortedDictionary<int, Fan> boardFans = new SortedDictionary<int, Fan>(
            Comparer<int>.Create((a, b) => FanOrder(a).CompareTo(FanOrder(b))));

        readonly List<int> expiredFans = new List<int>();

        // A pump header can report zero even when no pump is connected.
        readonly HashSet<int> activePumps = new HashSet<int>();

        // Retain only the last immutable input for the on-demand display explanation.
        public SensorSnapshot DisplayedFanFrame { get; private set; }
        public bool HidingNvmlFan { get { return !double.IsNaN(GpuFan.speed) && !fans.Contains(GpuFan); } }
        public bool PumpActive(int slot) { return activePumps.Contains(slot); }

        // A library tachometer bank can overlap the board vendor's named
        // headers. Prefer the named bank as a group, never infer wiring by RPM.
        bool preferNamedHeaders;
        static bool LibraryNumbered(ushort instance) { return instance >= 701 && instance <= 799; }
        public bool HidingNumberedFan(ushort instance) { return preferNamedHeaders && LibraryNumbered(instance); }

        bool PreferNamedHeaders()
        {
            int numbered = 0, named = 0;
            bool cpuHeader = false, caseHeader = false;
            foreach (var pair in boardFans)
            {
                var fan = pair.Value;
                if (LibraryNumbered(fan.instance)) { numbered++; continue; }
                // Compact system channels and same-source numbered channels are independent.
                if (BoardSlots.IsSystemFan(pair.Key)) return false;
                if (fan.instance / BoardSlots.Stride != 2 || pair.Key >= 400) continue;
                // Only enter on live readings. Once chosen, keep the same slots
                // through the normal five-second missing-data grace period.
                if (!preferNamedHeaders && double.IsNaN(fan.speed)) continue;
                named++;
                if (pair.Key / 100 == 1) cpuHeader = true;
                if (pair.Key / 100 == 3) caseHeader = true;
            }
            return cpuHeader && caseHeader && numbered > 0 && named >= numbered;
        }

        void UpdateFans(SensorSnapshot frame, DateTime utc, GpuDetails details)
        {
            // A GPU-only selection callback does not replace the chassis sample.
            if (frame != null || !Enhanced) DisplayedFanFrame = frame;
            if (details != null && details.Fan.At(utc).Valid)
            {
                GpuFan.speed = details.Fan.Value;
                missingFanTicks = 0;
            }
            else
            {
                GpuFan.speed = double.NaN;
                if (missingFanTicks < 25) missingFanTicks++;
            }
            bool showGpu = !Asleep && (!double.IsNaN(GpuFan.speed) || (fans.Contains(GpuFan) && missingFanTicks < 25));
            if (frame != null)
            {
                foreach (var fan in boardFans.Values) fan.speed = double.NaN;
                foreach (var entry in frame.Entries)
                {
                    int slot = BoardSlots.Header(entry.Instance);
                    var r = entry.Reading.At(utc);
                    if (entry.Metric != Metric.FanSpeed || slot == 0 || r.Source != Source.SensorHost ||
                        r.Unit != Unit.Rpm || !r.Valid || r.Value < 0 || r.Value >= 30000) continue;
                    if (BoardSlots.IsPump(slot))
                    {
                        if (r.Value > 0) activePumps.Add(slot);
                        else if (!activePumps.Contains(slot)) continue;
                    }
                    Fan fan;
                    if (!boardFans.TryGetValue(slot, out fan))
                        boardFans.Add(slot, fan = new Fan { name = BoardSlots.Label(slot) });
                    fan.speed = r.Value;
                    fan.instance = entry.Instance;
                    fan.lastSeen = r.TimestampUtc;
                }
                expiredFans.Clear();
                foreach (var pair in boardFans)
                    if (utc - pair.Value.lastSeen > Reading.Lifetime || utc < pair.Value.lastSeen)
                        expiredFans.Add(pair.Key);
                foreach (var id in expiredFans) boardFans.Remove(id);
                preferNamedHeaders = PreferNamedHeaders();
            }
            // Firmware can report the same fan as the display driver. Prefer
            // chassis channels across mobile adapter changes, including the
            // short unavailable window. Generic desktop headers can coexist.
            if (showGpu)
                foreach (var pair in boardFans)
                    if (!HidingNumberedFan(pair.Value.instance) && (BoardSlots.IsGpuFan(pair.Key) ||
                        (selected != null && selected.MobileDiscrete && BoardSlots.IsSystemFan(pair.Key))))
                    {
                        showGpu = false;
                        break;
                    }
            fans.Clear();
            foreach (var pair in boardFans)
            {
                if (HidingNumberedFan(pair.Value.instance)) continue;
                if (showGpu && pair.Key >= 300) { fans.Add(GpuFan); showGpu = false; }
                fans.Add(pair.Value);
            }
            if (showGpu) fans.Add(GpuFan);
        }
    }
}
