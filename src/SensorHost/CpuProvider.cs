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

        static SensorEntry[] Read(IHardware cpu, DateTime utc, bool probe)
        {
            // LHM may retain Value when a register read fails. Reset only the private
            // in-memory minimum before Update so an old Value alone cannot pass.
            foreach (var sensor in cpu.Sensors)
                if (Match(sensor) != null) sensor.ResetMin();
            cpu.Update();
            var found = new Dictionary<CpuSource, ISensor>();
            foreach (var sensor in cpu.Sensors)
            {
                var source = Match(sensor);
                if (source != null) found[source] = found.ContainsKey(source) ? null : sensor;
            }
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
            return entries.ToArray();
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
                    var clock = Stopwatch.StartNew();
                    long deadline = 1000;
                    for (int round = 0; ; round++)
                    {
                        // Anchor starts to the monotonic clock. Skip missed slots after a stall.
                        if (stop.WaitOne((int)Math.Max(0, deadline - clock.ElapsedMilliseconds))) break;
                        if (lease != null && !lease.Alive()) break;
                        var now = DateTime.UtcNow;
                        var entries = new List<SensorEntry>(Read(Cpu(computer), now, probe));
                        if (extras)
                        {
                            bool desktop = GpuAccess.Current().Desktop;
                            gpu.Append(computer, entries, now, desktop, probe);
                            try { board.Read(desktop).Append(entries, now, probe); }
                            catch (Exception e) { Trace.WriteLine(e.Message); }
                        }
                        publisher.Publish(now, entries.ToArray());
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
