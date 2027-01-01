using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Threading;
using GlassMonitor;

internal static class TelemetryTest
{
    static void Check(bool ok, string what)
    {
        if (!ok) throw new Exception(what);
    }

    // Use a local object with the same property names, never resolve a real COM server.
    sealed class SlowMonitor
    {
        public readonly ManualResetEvent Entered = new ManualResetEvent(false);
        public readonly ManualResetEvent Permit = new ManualResetEvent(false);
        public int Calls;
        public void Refresh()
        {
            Interlocked.Increment(ref Calls);
            Entered.Set();
            if (!Permit.WaitOne(3000)) throw new TimeoutException();
        }
        public object[] Sensors
        {
            get { return new object[] {
                new { name = "CPU Fan", current = 781, id = 1 },
                new { name = "Chassis Fan", current = 925, id = 2 },
                new { name = "Vcore (mV)", current = 1080, id = 3 }
            }; }
        }
    }

    static void DesktopBatch()
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var type = typeof(BoardProvider);
        var method = type.GetMethod("Vendor", flags);
        var pending = type.GetField("busy", flags);
        var fake = new SlowMonitor();
        using (fake.Entered)
        using (fake.Permit)
        using (var board = new BoardProvider(null))
        {
            type.GetField("asus", flags).SetValue(board, fake);
            var readings = new BoardReadings();
            object[] start = { readings, true, 0L };
            method.Invoke(board, start);
            Check(fake.Entered.WaitOne(2000), "simulated desktop provider started");
            for (int i = 0; i < 10; i++) method.Invoke(board, start);
            Check(fake.Calls == 1 && !readings.HasVendorFan, "no overlap while vendor blocked");
            fake.Permit.Set();
            Check(SpinWait.SpinUntil(() => !(bool)pending.GetValue(board), 2000), "vendor batch completed");
            fake.Entered.Reset();
            fake.Permit.Reset();
            method.Invoke(board, new object[] { readings, true, 1000L });
            var rows = new List<SensorEntry>();
            readings.Append(rows, DateTime.UtcNow, false);
            Check(rows.Count == 3 && readings.HasVendorFan &&
                rows.Exists(e => e.Instance == 9 && e.Reading.Value == 1.08), "fan batch with incidental Vcore");
            Check(fake.Entered.WaitOne(2000), "second asynchronous request");
            var suppressed = new BoardReadings();
            method.Invoke(board, new object[] { suppressed, false, 1100L });
            fake.Permit.Set();
            Check(SpinWait.SpinUntil(() => !(bool)pending.GetValue(board), 2000), "release deferred worker");
            method.Invoke(board, new object[] { suppressed, false, 2000L });
            Check(!suppressed.HasVendorFan && fake.Calls == 2, "conflict discards pending result");
        }
        Console.WriteLine("PASS desktop worker, blocked provider, no backlog, handoff and cancellation");
    }

    static void Main()
    {
        DesktopBatch();
        ThermalStatusTest.CheckSignals();
        DateTime t = new DateTime(2027, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        var svi = CpuSource.Identify("/amdcpu/0", "Core (SVI2 TFN)", Unit.Volts);
        var smu = CpuSource.Identify("/amdcpu/0", "VDDCR", Unit.Volts);
        var rows = new List<SensorEntry> { smu.Sample(1.15, true, t), svi.Sample(1.03, true, t) };
        CpuProvider.SelectVoltage(rows);
        Check(rows.Count == 1 && rows[0].Instance == 6, "direct SVI priority");
        rows.Clear();
        rows.Add(svi.Sample(1.03, false, t));
        rows.Add(smu.Sample(1.15, true, t));
        CpuProvider.SelectVoltage(rows);
        Check(rows.Count == 1 && rows[0].Instance == 12, "SMU fallback when SVI stale");
        rows.Add(svi.Sample(1.03, true, t));
        rows.Add(CpuSource.Identify("/amdcpu/0", "Core (SVI3 TFN)", Unit.Volts).Sample(1.04, true, t));
        CpuProvider.SelectVoltage(rows);
        Check(rows.Count == 0, "ambiguous rail rejected");

        var h = new SensorHistory();
        var extra = new SensorHistory.Extra();
        extra.Observe(0, false, true, "CPU Core", 1.6, true);
        extra.Observe(0, true, false, "Core Max", 86, true);
        extra.Observe(1, false, true, "anonymous", .648, true);
        extra.Observe(2, false, true, "anonymous", 1.229, true);
        extra.Observe(3, false, true, "anonymous", 1.5, false);
        extra.Observe(4, false, true, "anonymous", 0, true);
        extra.Observe(5, false, true, "anonymous", 2.04, true);
        extra.Observe(6, false, true, "anonymous", double.NaN, true);
        Check(extra.CodeCount == 2 && extra.MinCodeV == .648 && extra.MaxCodeV == 1.229, "exclude scalar and stale codes");
        DateTime lastRail = DateTime.MinValue;
        CpuProvider.AppendIntelReference(rows, extra, t, ref lastRail);
        Check(rows.Count == 1 && rows[0].Instance == 13 && rows[0].Reading.Value == 1.229 &&
            rows[0].Reading.TimestampUtc == t, "highest fresh per-core code on first sample");
        h.Add(t, rows, extra, -1);
        Check(h.Report(t, "unknown").Contains("1.229 13 2 0.648 1.229"), "code reference identified in history");
        rows.Clear();
        rows.Add(new SensorEntry(Metric.CpuVoltage, BoardSlots.Vcore, new Reading(1.09, Unit.Volts, Source.SensorHost, t)));
        CpuProvider.AppendIntelReference(rows, extra, t, ref lastRail);
        Check(rows.Count == 1 && rows[0].Instance == BoardSlots.Vcore, "board wins even with fresh codes");
        rows.Clear();
        CpuProvider.AppendIntelReference(rows, extra, t.AddSeconds(2), ref lastRail);
        Check(rows.Count == 0, "do not alternate sources on brief dropout");
        CpuProvider.AppendIntelReference(rows, new SensorHistory.Extra(), t.AddSeconds(3), ref lastRail);
        Check(rows.Count == 0, "never carry previous reference forward");
        CpuProvider.AppendIntelReference(rows, extra, t.AddSeconds(4), ref lastRail);
        Check(rows.Count == 1 && rows[0].Instance == 13, "reference after persistent board loss");
        rows.Clear();
        rows.Add(svi.Sample(1.2, true, t.AddSeconds(5)));
        CpuProvider.AppendIntelReference(rows, extra, t.AddSeconds(5), ref lastRail);
        Check(rows.Count == 1 && rows[0].Instance == svi.Id, "AMD SVI unaffected");
        Console.WriteLine("PASS Intel reference selection, history, dropout recovery and measured rail priority");
        for (int i = 0; i < 65; i++)
        {
            DateTime utc = t.AddSeconds(i);
            rows.Clear();
            rows.Add(CpuSource.Known[0].Sample(i == 63 ? 105 : 87, i != 62, utc));
            rows.Add(CpuSource.Known[1].Sample(36.15, true, utc));
            extra.Margin = i == 63 ? 0 : 18;
            h.Add(utc, rows, extra, i == 63 ? 3 : i == 62 ? -1 : i == 64 ? 2 : 0);
        }
        string report = h.Report(t.AddSeconds(64), "ok");
        Check(report.Contains("samples=60 validC=59 min/mean/maxC=87/87.31/105") &&
            report.Contains("activeSamples=1 knownSamples=59 unknownSamples=1 stickySamples=2 zeroMarginSamples=1") &&
            report.Contains("12:01:03.000 105 86 36.15 - - 2 0.648 1.229 0 1 1 0") &&
            report.Contains("12:01:02.000 - 86 36.15 - - 2 0.648 1.229 0 ? ? ?") &&
            !report.Contains("12:00:04."), "sample window, fresh-only aggregates and flags");
        Check(h.Report(t.AddSeconds(124), "unknown").Contains("samples=0 validC=0"), "expiry after suspend");
        h.Add(t, rows, extra, -1);
        Check(h.Report(t, "unknown").Contains("samples=1 validC=0"), "UTC rollback and stale origin");
        Console.WriteLine("PASS voltage precedence and 60s sample window, gaps, sticky flags and reversal");

        var ch = new SensorChannel(Guid.NewGuid());
        using (var host = new DiagnosticChannel(ch))
        using (var client = new DiagnosticChannel(ch))
        {
            string result = null;
            var worker = new Thread(new ThreadStart(delegate { result = client.Request(); }));
            worker.Start();
            for (int n = 0; n < 100 && !Diagnostics.Active; n++) { Thread.Sleep(10); host.CheckRequest(); }
            Check(Diagnostics.Active, "capture requested");
            for (int n = 0; n < 600; n++)
            {
                Diagnostics.Raw("Board", "SECRET USER", n, "rpm", "unknown channel");
                Diagnostics.Summary("sensor summary " + n);
            }
            Diagnostics.History(report);
            host.Complete();
            Check(worker.Join(5000) && result != null && result.Length <= 32752 && result.Contains(report) &&
                result.Contains("[truncated]") && !result.Contains("SECRET USER"), "full IPC retains history and redacts source");
            Console.WriteLine("PASS full diagnostic roundtrip: " + result.Length + " bytes, history " + report.Length);
        }
        var timer = Stopwatch.StartNew();
        for (int i = 0; i < 86400; i++) h.Add(t.AddSeconds(i), rows, extra, 0);
        timer.Stop();
        Console.WriteLine("PASS 86400 simulated ring updates in " + timer.Elapsed.TotalMilliseconds + " ms (no hardware)");
    }
}
