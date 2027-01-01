using System;
using System.Collections.Generic;
using System.Globalization;
using System.Diagnostics;
using System.Threading;
using LibreHardwareMonitor.Hardware;

namespace GlassMonitor
{
    internal static class CpuProvider
    {
        // The host publishes only the latest sample. LHM's day-long history is
        // independent of Value/Min and of the widget's own rolling charts.
        static void CurrentOnly(ISensor sensor)
        {
            sensor.ValuesTimeWindow = TimeSpan.Zero;
        }

        static void ConfigureHardware(IHardware hardware)
        {
            hardware.SensorAdded += CurrentOnly;
            foreach (var sensor in hardware.Sensors) CurrentOnly(sensor);
            foreach (var child in hardware.SubHardware) ConfigureHardware(child);
        }

        static CpuSource Match(ISensor sensor)
        {
            Unit unit;
            switch (sensor.SensorType)
            {
                case SensorType.Temperature: unit = Unit.Celsius; break;
                case SensorType.Power: unit = Unit.Watts; break;
                case SensorType.Voltage: unit = Unit.Volts; break;
                default: return null;
            }
            return CpuSource.Identify(sensor.Hardware.Identifier.ToString(), sensor.Name, unit);
        }

        static List<SensorEntry> Read(IHardware cpu, DateTime utc, bool probe, out SensorHistory.Extra extra, out int thermal)
        {
            extra = new SensorHistory.Extra();
            bool intel = cpu.Identifier.ToString() == "/intelcpu/0";
            // LHM may retain Value when a register read fails. Reset only the private
            // in-memory minimum before Update so an old Value alone cannot pass.
            foreach (var sensor in cpu.Sensors)
                if (Match(sensor) != null || (intel && (sensor.SensorType == SensorType.Voltage ||
                    (sensor.SensorType == SensorType.Temperature && sensor.Name == "Core Max")))) sensor.ResetMin();
            cpu.Update();
            thermal = ThermalStatus.Read(cpu, out extra.Margin);
            var found = new Dictionary<CpuSource, ISensor>();
            foreach (var sensor in cpu.Sensors)
            {
                var source = Match(sensor);
                if (source != null) found[source] = found.ContainsKey(source) ? null : sensor;
                if (intel && (sensor.SensorType == SensorType.Voltage || sensor.Name == "Core Max"))
                    extra.Observe(sensor.Index, sensor.SensorType == SensorType.Temperature,
                        sensor.SensorType == SensorType.Voltage, sensor.Name, sensor.Value ?? float.NaN, sensor.Min.HasValue);
            }
            if (Diagnostics.Active) try
            {
                int fans = 0;
                foreach (var s in cpu.Sensors)
                {
                    if (s.SensorType == SensorType.Fan)
                    {
                        fans++;
                        Diagnostics.Raw("CPU.LHM.Fan." + s.Index, s.Name, s.Value ?? float.NaN, "rpm",
                            "diagnostic only; freshness unknown");
                        continue;
                    }
                    if (s.SensorType != SensorType.Temperature && s.SensorType != SensorType.Power &&
                        s.SensorType != SensorType.Voltage) continue;
                    var source = Match(s);
                    Diagnostics.Raw("CPU.LHM." + s.Index, s.Name, s.Value ?? float.NaN, s.SensorType.ToString(),
                        intel && s.SensorType == SensorType.Voltage ?
                            (!s.Min.HasValue || !s.Value.HasValue ? "stale or missing; excluded" :
                            s.Index <= 0 ? "PERF_STATUS unbound; excluded" :
                            !BoardSlots.ValidCore(s.Value.Value) ? "invalid voltage code; excluded" :
                            "PERF_STATUS per-core reference candidate; not Vcore") :
                        source == null && s.SensorType == SensorType.Voltage ?
                            "not confirmed core-rail telemetry; excluded from Vcore" :
                        source == null ? "not mapped; freshness unknown" :
                        found[source] == null ? "ambiguous" : !s.Value.HasValue ? "missing" :
                        !s.Min.HasValue ? "stale" : !source.Plausible(s.Value.Value) ? "out of range" : "candidate");
                }
                Diagnostics.Summary("CPU.LHM fans=" + fans + " (CPU device only; see board for fan headers)");
                if (intel) Diagnostics.Summary("Intel PERF_STATUS fresh core codes=" + extra.CodeCount +
                    " | scalar CPU Core has no fixed affinity; neither channel confirms CPU rail voltage");
            }
            catch (Exception e) { Diagnostics.Fault("cpu-diagnostic", e); }
            var entries = new List<SensorEntry>();
            foreach (var pair in found)
            {
                var sensor = pair.Value;
                var entry = pair.Key.Sample(sensor == null ? null : sensor.Value,
                    sensor != null && sensor.Min.HasValue, utc);
                entries.Add(entry);
                if (probe)
                    Console.WriteLine("{0} | {1} | {2} | raw={3} | {4}",
                        sensor == null ? "ambiguous" : sensor.Identifier.ToString(), pair.Key.Name, pair.Key.Unit,
                        sensor == null || !sensor.Value.HasValue ? "null" :
                        sensor.Value.Value.ToString("R", CultureInfo.InvariantCulture), entry.Reading.Status);
            }
            // Keep a single voltage source. An unavailable SVI reading must not
            // shadow valid SMU fallback in the client's ambiguity check.
            SelectVoltage(entries);
            return entries;
        }

        internal static void SelectVoltage(List<SensorEntry> entries)
        {
            int primary = 0, voltageEntries = 0;
            bool smu = false;
            foreach (var e in entries)
                if (e.Metric == Metric.CpuVoltage)
                {
                    voltageEntries++;
                    if (!e.Reading.Valid) continue;
                    if (e.Instance == 12) smu = true;
                    else primary++;
                }
            if (voltageEntries < 2) return;
            if (primary == 1)
                entries.RemoveAll(e => e.Metric == Metric.CpuVoltage && (e.Instance == 12 || !e.Reading.Valid));
            else if (primary == 0 && smu)
                entries.RemoveAll(e => e.Metric == Metric.CpuVoltage && e.Instance != 12);
            else
            {
                if (primary > 1) Diagnostics.Summary("CPU rail sources ambiguous; use independent board fallback only");
                entries.RemoveAll(e => e.Metric == Metric.CpuVoltage);
            }
        }

        // Called only after merging the board frame. Extra contains this tick's
        // Intel-only codes. No additional hardware access or cached voltage.
        internal static void AppendIntelReference(List<SensorEntry> entries, SensorHistory.Extra extra,
            DateTime utc, ref DateTime lastRail)
        {
            foreach (var e in entries)
                if (e.Metric == Metric.CpuVoltage && e.Reading.Valid)
                {
                    lastRail = utc;
                    return;
                }
            if (extra.CodeCount == 0 || !extra.MaxCodeV.HasValue || !BoardSlots.ValidCore(extra.MaxCodeV.Value))
                return;
            // Do not alternate source semantics on one or two missing board
            // samples. A machine without a measured rail can use the first tick.
            if (utc >= lastRail && (utc - lastRail).TotalSeconds < 3)
            {
                Diagnostics.Summary("Intel reference deferred during brief board dropout");
                return;
            }
            if (entries.Count >= SensorProtocol.MaxEntries) return;
            entries.Add(CpuSource.IntelCode.Sample(extra.MaxCodeV, true, utc));
            Diagnostics.Summary("CPU voltage source=13 Intel PERF_STATUS max per-core reference, not measured Vcore");
        }

        static IHardware Cpu(Computer computer)
        {
            IHardware cpu = null;
            foreach (var hardware in computer.Hardware)
            {
                if (hardware.HardwareType != HardwareType.Cpu) continue;
                if (cpu != null) throw new NotSupportedException("Multiple CPU packages.");
                cpu = hardware;
            }
            if (cpu == null) throw new NotSupportedException("No CPU detected.");
            return cpu;
        }

        public static int Run(bool probe, ClientLease lease = null, Guid probeId = default(Guid), bool soak = false)
        {
            bool extras = !probe || probeId != Guid.Empty;
            var channel = new SensorChannel(probeId, probeId != Guid.Empty);
            var gpu = new GpuVoltage(channel);
            var computer = new Computer { IsCpuEnabled = true };
            computer.HardwareAdded += ConfigureHardware;
            using (var board = new BoardProvider(computer))
            using (var publisher = new SensorPublisher(channel))
            using (var diagnostics = new DiagnosticChannel(channel))
            // A wedged provider cannot outlive the widget indefinitely. Only our own
            // scheduled process exits, never another monitor or a development probe.
            using (var watchdog = lease == null ? null : new Timer(_ => Environment.Exit(4), null, 30000, Timeout.Infinite))
            using (var stop = new ManualResetEvent(false))
            {
                ConsoleCancelEventHandler cancel = (s, e) => { e.Cancel = true; stop.Set(); };
                Console.CancelKeyPress += cancel;
                try
                {
                    computer.Open();
                    var cpu = Cpu(computer);
                    Console.WriteLine("{0} {1}", cpu.Identifier, cpu.Name);
                    cpu.Update(); // establish the energy counter baseline
                    var history = new SensorHistory();
                    DateTime lastRail = DateTime.MinValue;
                    var clock = Stopwatch.StartNew();
                    long deadline = 1000;
                    for (int round = 0; ; round++)
                    {
                        // Anchor starts to the monotonic clock. Skip missed slots after a stall.
                        if (stop.WaitOne((int)Math.Max(0, deadline - clock.ElapsedMilliseconds))) break;
                        if (lease != null && !lease.Alive()) break;
                        if (lease != null) diagnostics.CheckRequest();
                        var now = DateTime.UtcNow;
                        SensorHistory.Extra extra;
                        int thermal;
                        var entries = Read(Cpu(computer), now, probe, out extra, out thermal);
                        if (extras)
                        {
                            bool desktop = GpuAccess.Current().Desktop;
                            gpu.Append(computer, entries, now, desktop, probe);
                            try { board.Read(desktop).Append(entries, now, probe); }
                            catch (Exception e) { Diagnostics.Fault("board", e); Trace.WriteLine(e.Message); }
                        }
                        AppendIntelReference(entries, extra, now, ref lastRail);
                        publisher.Publish(now, entries.ToArray());
                        history.Add(now, entries, extra, thermal);
                        if (Diagnostics.Active)
                        {
                            try { Diagnostics.History(history.Report(now, ThermalStatus.Reason)); }
                            catch (Exception e) { Diagnostics.Fault("diagnostic-history", e); }
                            int fanCount = 0;
                            foreach (var item in entries)
                                if (item.Metric == Metric.FanSpeed && item.Reading.Valid) fanCount++;
                            Diagnostics.Summary("Sample UTC " + now.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture) +
                                " | board fans in live frame=" + fanCount);
                            Diagnostics.Note("[Published readings]");
                            foreach (var entry in entries)
                                Diagnostics.Note("published " + entry.Metric + " " + entry.Reading.Status +
                                    (entry.Metric == Metric.FanSpeed ? " slot=" + entry.Instance : ""));
                            foreach (Metric metric in Enum.GetValues(typeof(Metric)))
                                if (!entries.Exists(e => e.Metric == metric && e.Reading.Valid))
                                    Diagnostics.Note(metric == Metric.FanSpeed ?
                                        "FanSpeed missing: no publishable board RPM; GPU diagnostics are separate" :
                                        metric + " missing: no valid host sample");
                            diagnostics.Complete();
                        }
                        if (watchdog != null) watchdog.Change(30000, Timeout.Infinite);
                        long elapsed = clock.ElapsedMilliseconds;
                        deadline = Math.Max(deadline + 1000, (elapsed / 1000 + 1) * 1000);
                        if (probe)
                        {
                            Console.WriteLine("FRAME {0} {1}", now.Ticks, entries.Count);
                            if (round == (extras ? (soak ? 299 : 9) : 2))
                            {
                                stop.WaitOne(1000); // Leave the last probe frame available to the reader.
                                break;
                            }
                        }
                    }
                    return 0;
                }
                finally
                {
                    Console.CancelKeyPress -= cancel;
                    computer.Close();
                }
            }
        }
    }
}
