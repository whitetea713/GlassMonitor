using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using GlassMonitor;

class CpuTest
{
    static int passed;
    static void Check(bool condition, string what)
    {
        if (!condition) throw new Exception(what);
        Console.WriteLine("PASS " + what);
        passed++;
    }

    static void Mapping()
    {
        var now = DateTime.UtcNow;
        var temp = CpuSource.Identify("/intelcpu/0", "CPU Package", Unit.Celsius);
        var power = CpuSource.Identify("/intelcpu/0", "CPU Package", Unit.Watts);
        var amd = CpuSource.Identify("/amdcpu/0", "Core (Tctl/Tdie)", Unit.Celsius);
        var die = CpuSource.Identify("/amdcpu/0", "Core (Tdie)", Unit.Celsius);
        var v = CpuSource.Identify("/amdcpu/0", "Core (SVI2 TFN)", Unit.Volts);
        var smu = CpuSource.Identify("/amdcpu/0", "VDDCR", Unit.Volts);
        Check(smu.Id == 12 && CpuSource.Identify("/amdcpu/0", "VDDCR SoC", Unit.Volts) == null &&
            CpuSource.Identify("/intelcpu/0", "VDDCR", Unit.Volts) == null &&
            CpuSource.Identify("/amdcpu/0", "VDD Misc", Unit.Volts) == null, "AMD SMU VDDCR only");
        var railFrame = SensorProtocol.Decode(SensorProtocol.Encode(now, false, smu.Sample(1.13, true, now)), false, now);
        Check(Math.Abs(CpuSource.Resolve(railFrame, Metric.CpuVoltage,
            new Reading(double.NaN, Unit.Volts, Source.Windows, now), now).Value - 1.13) < .0001,
            "AMD SMU source live roundtrip");
        Check(temp.Id == 1 && power.Id == 2 && amd.Id == 3 && die.Id == 4 &&
            CpuSource.Identify("/amdcpu/0", "Package", Unit.Watts).Id == 5 && v.Id == 6, "source IDs");
        Check(CpuSource.Identify("/amdcpu/0", "CPU VDDCR_VDD Voltage (SVI3 TFN)", Unit.Volts).Id == 11 &&
              CpuSource.Identify("/amdcpu/0", "Core (SVI3 TFN)", Unit.Volts).Id == 10 &&
              CpuSource.Identify("/amdcpu/0", "SoC (SVI3 TFN)", Unit.Volts) == null, "explicit SVI3 core rail only");
        Check(CpuSource.Identify("/intelcpu/0", "CPU Core", Unit.Volts) == null &&
              CpuSource.Identify("/amdcpu/0", "Core #1 VID", Unit.Volts) == null &&
              CpuSource.Identify("/intelcpu/0", CpuSource.IntelCode.Name, Unit.Volts) == null, "no raw sensor mapped to aggregate");
        Check(CpuSource.Identify("/amdcpu/0", "Core (Tctl)", Unit.Celsius) == null &&
              CpuSource.Identify("/intelcpu/0", "Core Max", Unit.Celsius) == null, "no control or peak substitute");
        Check(CpuSource.Identify("/amdcpu/0", "CPU Package", Unit.Celsius) == null &&
              CpuSource.Identify("/intelcpu/1", "CPU Package", Unit.Celsius) == null, "foreign CPU");
        Check(!power.Sample(0, true, now).Reading.Valid && !temp.Sample(null, true, now).Reading.Valid, "null and zero");
        Check(!power.Sample(double.PositiveInfinity, true, now).Reading.Valid &&
              !temp.Sample(double.NaN, true, now).Reading.Valid && !v.Sample(3, true, now).Reading.Valid, "invalid values");
        Check(power.Sample(57, false, now).Reading.Status == Status.Stale, "retained register");
        var fallback = new Reading(35, Unit.Celsius, Source.Windows, now);
        var intel = temp.Sample(57, true, now);
        var amdTemp = amd.Sample(48, true, now);
        var reference = CpuSource.IntelCode.Sample(1.229, true, now);
        var referenceFrame = SensorProtocol.Decode(SensorProtocol.Encode(now, false, intel, reference), false, now);
        var noVolts = new Reading(double.NaN, Unit.Volts, Source.Windows, now);
        bool isCode;
        Check(reference.Instance == 13 && CpuSource.Resolve(referenceFrame, Metric.CpuVoltage, noVolts, now, out isCode).Value == 1.229 &&
            isCode && CpuSource.Resolve(referenceFrame, Metric.CpuTemperature, fallback, now).Value == 57,
            "Intel reference and package readings share v1 frame");
        Check(!CpuSource.Resolve(referenceFrame, Metric.CpuVoltage, noVolts, now.AddSeconds(6), out isCode).Valid &&
            !isCode, "expired Intel code");
        var mixed = new SensorSnapshot(LinkState.Ready, new[] { amdTemp, reference });
        Check(!CpuSource.Resolve(mixed, Metric.CpuVoltage, noVolts, now, out isCode).Valid && !isCode,
            "Intel reference cannot replace AMD supply");
        Check(!CpuSource.IntelCode.Sample(0, true, now).Reading.Valid &&
            !CpuSource.IntelCode.Sample(double.NaN, true, now).Reading.Valid &&
            !CpuSource.IntelCode.Sample(1.25, false, now).Reading.Valid, "invalid and stale reference rejected");
        var frame = SensorProtocol.Decode(SensorProtocol.Encode(now, false, intel, power.Sample(60, true, now)), false, now);
        Check(CpuSource.Resolve(frame, Metric.CpuTemperature, fallback, now).Value == 57 &&
            CpuSource.Resolve(frame, Metric.CpuPower, new Reading(double.NaN, Unit.Watts, Source.Windows, now), now).Value == 60, "Intel live format in memory");
        Check(!CpuSource.Resolve(frame, Metric.CpuTemperature, fallback, now.AddSeconds(6)).Valid, "expired");
        Func<SensorEntry[], double> read = entries => CpuSource.Resolve(new SensorSnapshot(LinkState.Ready, entries),
            Metric.CpuTemperature, fallback, now).Value;
        Check(read(new[]{amdTemp}) == 48 && read(new[]{die.Sample(52, true, now)}) == 52, "AMD temperatures");
        Check(read(new[]{amdTemp, die.Sample(52, true, now)}) == 35, "ambiguous AMD");
        Check(read(new[]{intel, amdTemp}) == 35, "mixed platforms");
        Check(read(new[]{temp.Sample(null, true, now)}) == 35, "unavailable preserves basic");
        Check(read(new[]{new SensorEntry(Metric.CpuTemperature, 1, new Reading(50, Unit.Celsius, Source.Simulated, now))}) == 35,
            "reject simulated source");
        Check(CpuSource.Resolve(new SensorSnapshot(LinkState.Offline), Metric.CpuTemperature, fallback, now).Value == 35, "offline");
    }

    static void Probe(string exe)
    {
        var reader = new SensorReader();
        Check(reader.Collect(DateTime.UtcNow).State == LinkState.Offline, "no live publisher");
        using (var child = Process.Start(new ProcessStartInfo(Path.GetFullPath(exe), "--probe") {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true }))
        {
            try
            {
                int count = 0;
                long last = 0;
                bool warming = false;
                while (count < 3)
                {
                    var line = child.StandardOutput.ReadLineAsync();
                    if (!line.Wait(15000) || line.Result == null) throw new Exception("Probe failed");
                    Console.WriteLine(line.Result);
                    if (!line.Result.StartsWith("FRAME "))
                    {
                        if (!warming && count == 0)
                        {
                            var first = reader.Collect(DateTime.UtcNow);
                            Check(first.State == LinkState.Initializing && first.Entries.Length == 0, "warming without readings");
                            warming = true;
                        }
                        continue;
                    }
                    var parts = line.Result.Split(' ');
                    long ticks = long.Parse(parts[1], CultureInfo.InvariantCulture);
                    var frame = reader.Collect(DateTime.UtcNow);
                    Check(frame.State == LinkState.Ready && ticks > last &&
                        frame.Entries.Length == int.Parse(parts[2]) && frame.Entries.Length > 0, "nonempty live frame");
                    foreach (var e in frame.Entries)
                    {
                        var source = Array.Find(CpuSource.Known, x => x.Id == e.Instance && x.Metric == e.Metric);
                        var r = e.Reading;
                        Check(source != null && r.Source == Source.SensorHost && r.TimestampUtc.Ticks == ticks &&
                            r.Unit == source.Unit && (r.Valid ? source.Plausible(r.Value) : double.IsNaN(r.Value)),
                            e.Metric + " " + r.Status + " " + r.Value);
                    }
                    if (last != 0) Console.WriteLine("Start interval {0:F1} ms", TimeSpan.FromTicks(ticks - last).TotalMilliseconds);
                    last = ticks;
                    count++;
                }
                Check(child.WaitForExit(5000) && child.ExitCode == 0, "probe exit");
                Check(reader.Collect(DateTime.UtcNow).State == LinkState.Offline, "live channel released");
            }
            finally { if (!child.HasExited) child.Kill(); }
        }
    }

    static int Main(string[] args)
    {
        try
        {
            Mapping();
            if (args.Length == 1) Probe(args[0]);
            Console.WriteLine("Passed {0} CPU checks", passed);
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }
}
