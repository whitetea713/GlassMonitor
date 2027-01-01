using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using GlassMonitor;

class DiagnosticsTest
{
    static void Check(bool value, string test)
    {
        if (!value) throw new Exception(test);
    }

    static List<SensorEntry> BoardSample(string secret, DateTime now)
    {
        var board = new BoardReadings();
        board.Add(BoardOrigin.Library, secret, "CPU Fan", false, 0, BoardProbe.SuperIO, 1);
        board.Add(BoardOrigin.Library, secret, "CPU Fan", false, 777, BoardProbe.SuperIO, 1);
        board.Add(BoardOrigin.Shared, "second", "CPU Fan", false, 899, BoardProbe.SharedLhm, 2);
        board.Add(BoardOrigin.Shared, "third", "SYS FAN", false, 1125, BoardProbe.SharedOhm, 3);
        board.Add(BoardOrigin.Vendor, "fourth", "AIO Pump", false, 0, BoardProbe.Asus, 4);
        board.Add(BoardOrigin.Library, "unknown", "Fan #1", false, 915, BoardProbe.EmbeddedController, 5);
        board.Add(BoardOrigin.Library, "invalid", "CPU OPT", false, 30000, BoardProbe.SuperIO, 6);
        board.Add(BoardOrigin.Vendor, "ambiguous", "Fan Duty", false, 65, BoardProbe.Asus, 7);
        board.Add(BoardOrigin.Shared, "redacted", secret, false, 500, BoardProbe.SharedLhm, 8);
        board.Add(BoardOrigin.Library, "stale", "CPU OPT", false, double.NaN, BoardProbe.SuperIO, 9);
        var entries = new List<SensorEntry>();
        board.Append(entries, now, false);
        return entries;
    }

    static void BoardDiagnostics(string secret)
    {
        var now = DateTime.UtcNow;
        var live = BoardSample(secret, now);
        Check(!Diagnostics.Active, "Normal board polling does not start diagnostics");
        Diagnostics.Begin();
        BoardReadings.FanSummary(BoardProbe.Motherboard, 0);
        BoardReadings.FanSummary(BoardProbe.SharedLhm, 4, 2, 1, 1);
        BoardReadings.FanSummary(BoardProbe.Asus, 0, 0, 1);
        var traced = BoardSample(secret, now);
        var report = Diagnostics.Finish();
        Check(live.Count == 4 && traced.Count == live.Count, "No extra fan records");
        for (int i = 0; i < live.Count; i++)
            Check(live[i].Instance == traced[i].Instance && live[i].Reading.Value == traced[i].Reading.Value &&
                live[i].Reading.TimestampUtc == traced[i].Reading.TimestampUtc, "No change to fan selection");
        Check(report.Contains("Board.LHM.SuperIO.1") && report.Contains("Board.LHM.EmbeddedController.5") &&
            report.Contains("Board.Shared.LHM.2") && report.Contains("Board.Shared.OHM.3") &&
            report.Contains("Board.Vendor.aaHM.4") && report.Contains("Board.LHM.Motherboard fans=0") &&
            report.Contains("no fan sensors exposed") && report.Contains("partial scan"), "Distinct board sources");
        Check(report.Contains("out of range; rejected") && report.Contains("duplicate ignored") &&
            report.Contains("lower priority") && report.Contains("pump 0 rpm published") &&
            report.Contains("65 raw | not mapped") && report.Contains("missing or stale") &&
            report.Contains("filtered=2 errors=1 missing=1"), "Raw and filtered fan reasons");
        Check(!report.Contains("Example") && !report.Contains("S-1-5-") && !report.Contains("Fan Duty") &&
            report.Contains("[unlisted]"), "Redacted user labels and identifiers");
    }

    static void Main()
    {
        const string secret = @"C:\Users\Example\private.txt S-1-5-21-123";
        Check(Diagnostics.SafeName("CPU Package") == "CPU Package" &&
              Diagnostics.SafeName("CPU Fan #1") == "CPU Fan #1" &&
              Diagnostics.SafeName("Core (Tctl/Tdie)") == "Core (Tctl/Tdie)", "Known sensor names");
        Check(Diagnostics.SafeName(secret) == "[unlisted]" &&
              Diagnostics.SafeName("Vcore\nprivate") == "[unlisted]", "Reject custom labels");
        BoardDiagnostics(secret);
        Diagnostics.Begin();
        Diagnostics.ObservedFan("GPU.LHM.NVIDIA", 0, "GPU Fan", 0, true);
        Diagnostics.ObservedFan("GPU.LHM.AMD", 1, secret, 917, false);
        Diagnostics.ObservedFan("GPU.LHM.NVIDIA", 2, "GPU", null, false);
        Diagnostics.ObservedFan("GPU.LHM.AMD", 3, "GPU Fan #2", 30000, true);
        string gpu = Diagnostics.Finish();
        Check(gpu.StartsWith("[Fan diagnostics v2]") &&
            gpu.Contains("GPU.LHM.NVIDIA.Fan.0 | GPU Fan | 0 rpm | candidate; diagnostic only") &&
            gpu.Contains("GPU.LHM.AMD.Fan.1 | [unlisted] | 917 rpm | no fresh sample") &&
            gpu.Contains("NaN rpm | missing") && gpu.Contains("30000 rpm | invalid") && !gpu.Contains("Example"),
            "GPU observations distinguish missing, stale, invalid and zero");
        Console.WriteLine("PASS source, selection parity, GPU freshness, zero RPM and redaction");
        for (int i = 0; i < 20; i++) Diagnostics.Fault("error-" + i, new Exception(secret));
        Check(!Diagnostics.Events().Contains("error-3 ") && Diagnostics.Events().Contains("error-19 ") &&
              !Diagnostics.Events().Contains("Example"), "Bounded events without messages");
        var buffer = new byte[32768];
        BitConverter.GetBytes(0x31444D47).CopyTo(buffer, 0);
        BitConverter.GetBytes(1).CopyTo(buffer, 4);
        long t = DateTime.UtcNow.Ticks;
        BitConverter.GetBytes(t).CopyTo(buffer, 8);
        buffer[16] = 65;
        Check(DiagnosticChannel.Decode(buffer, t) == "A" && DiagnosticChannel.Decode(buffer, t+1) == null, "Freshness");
        buffer[16] = 0;
        Check(DiagnosticChannel.Decode(buffer, t) == null, "Embedded null");
        BitConverter.GetBytes(int.MaxValue).CopyTo(buffer, 4);
        Check(DiagnosticChannel.Decode(buffer, t) == null, "Invalid length");
        var channel = new SensorChannel(Guid.NewGuid());
        using (var host = new DiagnosticChannel(channel))
        using (var client = new DiagnosticChannel(channel))
        {
            host.CheckRequest();
            Check(!Diagnostics.Active, "No default capture");
            for (int pass = 0; pass < 2; pass++)
            {
                string data = null;
                var worker = new Thread(new ThreadStart(delegate { data = client.Request(); }));
                worker.Start();
                for (int n = 0; n < 80 && !Diagnostics.Active; n++)
                {
                    Thread.Sleep(10);
                    host.CheckRequest();
                }
                Check(Diagnostics.Active, "Signal reached host");
                Diagnostics.Note("test " + pass);
                var board = new BoardReadings();
                board.Add(BoardOrigin.Shared, secret, secret, false, 1200);
                board.Add(BoardOrigin.Library, "a", "VCore", true, 2.04);
                board.Add(BoardOrigin.Library, "b", "CPU Fan", false, 0);
                board.Add(BoardOrigin.Library, "c", "CPU Fan", false, 900);
                host.Complete();
                Check(worker.Join(5000) && data != null && data.Contains("test " + pass) &&
                    data.Contains("not mapped") && data.Contains("rejected") && data.Contains("ambiguous") &&
                    data.Contains("0 rpm") && !data.Contains("Example") && !Diagnostics.Active, "Round trip");
            }
            Diagnostics.Begin();
            for (int i = 0; i < 600; i++) Diagnostics.ObservedFan("GPU.LHM", i, secret, 960, true);
            BoardReadings.FanSummary(BoardProbe.SuperIO, 3);
            string truncated = Diagnostics.Finish();
            Check(truncated.Length <= buffer.Length - 16 && truncated.Contains("[truncated]") &&
                truncated.Contains("Board.LHM.SuperIO fans=3") && !truncated.Contains("Example"),
                "Bounded raw diagnostics retain source summary");
            var watch = Stopwatch.StartNew();
            Check(client.Request() == null && watch.ElapsedMilliseconds < 5500, "No stale reply on timeout");
        }
        Console.WriteLine("PASS diagnostic channel, privacy, missing values, conflicts, event limit and timeout");
    }
}
