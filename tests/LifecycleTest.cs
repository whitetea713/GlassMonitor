using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Security.Principal;
using GlassMonitor;

class LifecycleTest
{
    static int passed;
    static void Check(bool condition, string label)
    {
        if (!condition) throw new InvalidOperationException(label);
        Console.WriteLine("PASS " + label);
        passed++;
    }

    static void Retries()
    {
        var retry = new RetrySchedule();
        foreach (LinkState state in Enum.GetValues(typeof(LinkState)))
            if (state != LinkState.Offline) Check(!retry.Due(state, 0), "no duplicate on " + state);
        long at = 0;
        foreach (int seconds in new[]{5,10,20,40,60,60})
        {
            Check(retry.Due(LinkState.Offline, at), "request at " + at);
            at += seconds * 1000;
            Check(!retry.Due(LinkState.Offline, at - 1), "backoff " + seconds);
        }
        retry.Due(LinkState.Offline, at);
        retry.Due(LinkState.Ready, at+1000);
        retry.Due(LinkState.Ready, at+31000);
        Check(retry.Due(LinkState.Offline, at+32000), "stable recovery resets delay");
    }

    static SensorSnapshot WaitReady(SensorReader reader, EventWaitHandle pulse)
    {
        var clock = Stopwatch.StartNew();
        while (clock.ElapsedMilliseconds < 12000)
        {
            pulse.Set();
            var frame = reader.Collect(DateTime.UtcNow);
            if (frame.State == LinkState.Ready) return frame;
            Thread.Sleep(150);
        }
        throw new TimeoutException("No sensor frame");
    }

    // Replace only the scheduler call with an ordinary child. Use the real UI
    // controller, retry timer, lease, host and memory-mapped protocol.
    static void Recovery(ProcessStartInfo options)
    {
        Process host = null;
        int starts = 0;
        try
        {
            using (var client = new EnhancedClient(delegate {
                host = Process.Start(options);
                Interlocked.Increment(ref starts);
            }))
            {
                for (int round = 1; round <= 2; round++)
                {
                    var timer = Stopwatch.StartNew();
                    while (timer.ElapsedMilliseconds < 15000)
                    {
                        var snapshot = client.Collect(DateTime.UtcNow);
                        if (snapshot.State == LinkState.Ready) break;
                        Thread.Sleep(200);
                    }
                    Check(timer.ElapsedMilliseconds < 15000 && Volatile.Read(ref starts) == round,
                        round == 1 ? "client requested one host" : "client restored after crash");
                    if (round == 1)
                    {
                        host.Kill();
                        host.WaitForExit();
                        host.Dispose();
                        host = null;
                        Check(client.Collect(DateTime.UtcNow).State == LinkState.Offline, "client immediate fallback");
                    }
                }
            }
            Check(host.WaitForExit(6000) && host.ExitCode == 0, "client disposal releases host");
        }
        finally
        {
            if (host != null)
            {
                if (!host.HasExited) host.Kill();
                host.Dispose();
            }
        }
    }

    static void Local(string exe)
    {
        var reader = new SensorReader();
        Check(reader.Collect(DateTime.UtcNow).State == LinkState.Offline, "unused channel");
        var options = new ProcessStartInfo(exe, "--managed") { UseShellExecute = false, CreateNoWindow = true };
        using (var host = Process.Start(options))
            Check(host.WaitForExit(4000) && host.ExitCode == 3, "no client, no hardware");
        Recovery(options);
        foreach (var mode in new[]{"crash", "close", "hang"})
        {
            bool first;
            using (var pulse = new EventWaitHandle(false, EventResetMode.AutoReset, new SensorChannel(Guid.Empty).Pulse, out first))
            {
                Check(first, "exclusive client " + mode);
                pulse.Set();
                using (var host = Process.Start(options))
                {
                    try
                    {
                        var frame = WaitReady(reader, pulse);
                        Check(frame.State == LinkState.Ready, "managed publish " + mode);
                        if (mode == "crash") host.Kill();
                        if (mode == "close") pulse.Dispose();
                        Check(host.WaitForExit(mode == "hang" ? 18000 : 5500), "bounded exit " + mode);
                        if (mode != "crash") Check(host.ExitCode == 0, "clean shutdown " + mode);
                        Check(reader.Collect(DateTime.UtcNow).State == LinkState.Offline, "no stale host " + mode);
                    }
                    finally { if (!host.HasExited) host.Kill(); }
                }
            }
        }
    }

    static int Main(string[] args)
    {
        try
        {
            Check(!new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator), "ordinary user");
            Check(EnhancedClient.Open() == null, "default off");
            Retries();
            if (args.Length == 1) Local(Path.GetFullPath(args[0]));
            Console.WriteLine("Passed {0} lifecycle checks", passed);
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }
}
