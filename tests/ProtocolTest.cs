using System;
using System.Diagnostics;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Threading;
using GlassMonitor;

class ProtocolTest
{
    static int passed;
    static string exe;
    static void Check(bool condition, string label)
    {
        if (!condition) throw new Exception(label);
        Console.WriteLine("PASS " + label);
        passed++;
    }

    static Process Start(string arguments)
    {
        return Process.Start(new ProcessStartInfo(exe, arguments)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true
        });
    }

    static void Exit(Process host)
    {
        if (host.HasExited) return;
        host.StandardInput.Close();
        if (!host.WaitForExit(3000))
        {
            host.Kill();
            host.WaitForExit();
            throw new Exception("Test child did not stop on EOF");
        }
    }

    static void Rejected(string arguments, int expected)
    {
        using (var p = Start(arguments))
        {
            Exit(p);
            Check(p.ExitCode == expected, "refuse " + (expected == 1 ? "second publisher" : "non-test endpoint"));
        }
    }

    static void Loopback(Guid id, bool crash)
    {
        var reader = new SensorReader(id);
        var args = "--simulate " + id.ToString("N");
        Check(reader.Collect(DateTime.UtcNow).State == LinkState.Offline, "no publisher");
        using (var child = Start(args))
        {
            try
            {
                var line = child.StandardOutput.ReadLineAsync();
                if (!line.Wait(5000)) throw new Exception("Host startup timed out");
                if (line.Result != "READY") throw new Exception("Host failed: " + child.StandardError.ReadToEnd());
                DateTime now = DateTime.UtcNow;
                bool denied = false;
                try
                {
                    using (MemoryMappedFile.OpenExisting(new SensorChannel(id).Name, MemoryMappedFileRights.Write)) { }
                }
                catch (UnauthorizedAccessException) { denied = true; }
                Check(denied, "client cannot open mapping for write");
                var snapshot = reader.Collect(now);
                Check(snapshot.State == LinkState.Ready && snapshot.Entries.Length == 3, "read cross-process frame: " + snapshot.State);
                var fallback = new Reading(32, Unit.Celsius, Source.Windows, now);
                var chosen = snapshot.Resolve(Metric.CpuTemperature, 0, fallback, now);
                Check(chosen.Valid && chosen.Value == 51.5 && chosen.Source == Source.Simulated, "select fresh value");
                var rpm = new Reading(820, Unit.Rpm, Source.Windows, now);
                Check(snapshot.Resolve(Metric.FanSpeed, 0, rpm, now).Value == 0, "zero RPM remains valid");
                Check(snapshot.Resolve(Metric.FanSpeed, 1, rpm, now).Value == 820, "invalid entry uses local reading");
                Check(new SensorReader(Guid.NewGuid()).Collect(now).State == LinkState.Offline, "separate test channel");
                if (crash)
                {
                    child.Kill(); // Only the test process returned by Start above.
                    if (!child.WaitForExit(3000)) throw new Exception("Test child still alive");
                }
                else
                {
                    Rejected(args, 1);
                    Thread.Sleep(5200);
                    Check(!child.HasExited, "publisher still running during expiry");
                    var stale = reader.Collect(DateTime.UtcNow);
                    Check(stale.State == LinkState.Expired && stale.Entries.Length == 0, "real five-second expiry");
                }
            }
            finally { Exit(child); }
            if (!crash) Check(child.ExitCode == 0, "clean exit on EOF");
        }
        DateTime end = DateTime.UtcNow;
        var offline = reader.Collect(end);
        var local = new Reading(29, Unit.Celsius, Source.Windows, end);
        Check(offline.State == LinkState.Offline && offline.Entries.Length == 0 &&
              offline.Resolve(Metric.CpuTemperature, 0, local, end).Value == 29,
              crash ? "immediate fallback after unexpected exit" : "fallback after clean exit");
    }

    // Use a private test map to send frames the real writer deliberately refuses to emit.
    static void Faults()
    {
        var id = Guid.NewGuid();
        var channel = new SensorChannel(id);
        var reader = new SensorReader(id);
        var now = DateTime.UtcNow;
        var sample = new SensorEntry(Metric.CpuPower, 0, new Reading(22, Unit.Watts, Source.Simulated, now));
        byte[] valid = SensorProtocol.Encode(now, true, sample);
        Check(valid.Length == 40 && valid[0] == 'G' && valid[3] == 'H' && valid[4] == 1 &&
            valid[8] == 40 && valid[12] == 1 && valid[24] == 2 && valid[28] == 4 &&
            valid[29] == 1 && valid[30] == 5, "v1 layout");
        Check(SensorProtocol.Decode(valid, false, now).State == LinkState.Invalid, "simulated frame refused on live channel");
        Check(SensorProtocol.Decode(new byte[23], true, now).State == LinkState.Invalid, "truncated header");
        Check(SensorProtocol.Decode(valid, true, now.AddSeconds(5)).State == LinkState.Ready, "exact TTL boundary");
        var records = new SensorEntry[SensorProtocol.MaxEntries];
        for (ushort i = 0; i < records.Length; i++)
            records[i] = new SensorEntry(Metric.FanSpeed, i, new Reading(i, Unit.Rpm, Source.Simulated, now));
        byte[] full = SensorProtocol.Encode(now, true, records);
        Check(full.Length == SensorProtocol.Capacity && SensorProtocol.Decode(full, true, now).Entries.Length == 64, "maximum batch");
        full[42] = 0;
        Check(SensorProtocol.Decode(full, true, now).State == LinkState.Invalid, "duplicate key");
        using (var gate = new Mutex(false, channel.Gate))
        using (var map = MemoryMappedFile.CreateNew(channel.Name, SensorProtocol.Capacity))
        using (var view = map.CreateViewAccessor())
        {
            var cold = reader.Collect(now);
            Check(cold.State == LinkState.Initializing && cold.Entries.Length == 0, "empty mapping warming up");
            Check(SensorProtocol.Decode(new byte[24], true, now).State == LinkState.Invalid, "short zeros invalid");
            Action<int, byte[], LinkState, string> fault = delegate(int offset, byte[] change, LinkState expected, string name)
            {
                view.WriteArray(0, valid, 0, valid.Length);
                view.WriteArray(offset, change, 0, change.Length);
                var result = reader.Collect(now);
                Check(result.State == expected && result.Entries.Length == 0, name);
            };
            fault(0, new byte[]{0}, LinkState.Invalid, "uncommitted magic");
            fault(0, new byte[4], LinkState.Invalid, "partial write is not warmup");
            fault(4, BitConverter.GetBytes((ushort)0), LinkState.Incompatible, "older version");
            fault(4, BitConverter.GetBytes((ushort)2), LinkState.Incompatible, "newer version");
            fault(8, BitConverter.GetBytes(39), LinkState.Invalid, "length mismatch");
            fault(12, BitConverter.GetBytes(int.MaxValue), LinkState.Invalid, "oversized count");
            fault(16, BitConverter.GetBytes(now.Ticks + 1), LinkState.Invalid, "future timestamp");
            fault(28, new byte[]{(byte)Unit.Volts}, LinkState.Invalid, "wrong unit");
            fault(29, new byte[]{255}, LinkState.Invalid, "unknown status");
            fault(30, new byte[]{(byte)Source.SensorHost}, LinkState.Invalid, "wrong source");
            fault(32, BitConverter.GetBytes(double.NaN), LinkState.Invalid, "nonfinite value");
            view.WriteArray(0, valid, 0, valid.Length);
            gate.WaitOne();
            var busy = System.Threading.Tasks.Task.Factory.StartNew(() => reader.Collect(now));
            try { Check(busy.Wait(1000) && busy.Result.State == LinkState.Busy, "nonblocking when writer owns mutex"); }
            finally { gate.ReleaseMutex(); }
            Check(reader.Collect(now).State == LinkState.Ready, "recovery after invalid frames");
            Check(reader.Collect(now.AddTicks(-1)).State == LinkState.Invalid, "strict explicit clock");
            Check(reader.CollectLive().State == LinkState.Ready, "live clock acquired after read");
        }
    }

    static int Main(string[] args)
    {
        try
        {
            exe = Path.GetFullPath(args[0]);
            Rejected("", 2);
            Rejected("--simulate " + Guid.Empty.ToString("N"), 2);
            Faults();
            var id = Guid.NewGuid();
            Loopback(id, false);
            Loopback(id, true);
            Console.WriteLine("Passed {0} protocol checks", passed);
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }
}
