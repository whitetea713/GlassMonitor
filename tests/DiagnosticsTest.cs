using System;
using System.Diagnostics;
using System.Threading;
using GlassMonitor;

class DiagnosticsTest
{
    static void Check(bool value, string test)
    {
        if (!value) throw new Exception(test);
    }

    static void Main()
    {
        const string secret = @"C:\Users\Example\private.txt S-1-5-21-123";
        Check(Diagnostics.SafeName("CPU Package") == "CPU Package" &&
              Diagnostics.SafeName("CPU Fan #1") == "CPU Fan #1" &&
              Diagnostics.SafeName("Core (Tctl/Tdie)") == "Core (Tctl/Tdie)", "Known sensor names");
        Check(Diagnostics.SafeName(secret) == "[unlisted]" &&
              Diagnostics.SafeName("Vcore\nprivate") == "[unlisted]", "Reject custom labels");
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
            var watch = Stopwatch.StartNew();
            Check(client.Request() == null && watch.ElapsedMilliseconds < 5500, "No stale reply on timeout");
        }
        Console.WriteLine("PASS diagnostic channel, privacy, missing values, conflicts, event limit and timeout");
    }
}
