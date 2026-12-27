using System;
using System.Collections.Generic;
using System.Threading;
using System.Diagnostics;
using System.IO;
using GlassMonitor;

class HardwareTest
{
    static int passed;
    static void Check(bool ok, string name)
    {
        if (!ok) throw new Exception(name);
        passed++;
    }

    static void Merge()
    {
        var now = DateTime.UtcNow;
        var b = new BoardReadings();
        b.Add(BoardOrigin.Library, "a", "CPU Fan", false, 700);
        b.Add(BoardOrigin.Shared, "b", "CPU_FAN1", false, 701);
        b.Add(BoardOrigin.Shared, "c", "SYS_FAN #2", false, 700);
        b.Add(BoardOrigin.Vendor, "d", "Chassis Fan 2", false, 750);
        b.Add(BoardOrigin.Vendor, "e", "Chassis Fan", false, 744);
        b.Add(BoardOrigin.Vendor, "f", "AIO Pump", false, 0);
        b.Add(BoardOrigin.Library, "g", "CPU OPT", false, double.NaN);
        b.Add(BoardOrigin.Vendor, "h", "CPU OPT", false, 500);
        var entries = new List<SensorEntry>();
        b.Append(entries, now, false);
        Check(entries.Count == 5, "merge per header");
        Check(entries.Exists(e=>e.Instance == 101 && e.Reading.Value == 700), "library preferred");
        Check(entries.Exists(e=>e.Instance == 1302 && e.Reading.Value == 700), "equal speeds distinct");
        Check(entries.Exists(e=>e.Instance == 2301 && e.Reading.Value == 744), "vendor fills gap");
        Check(entries.Exists(e=>e.Instance == 2401 && e.Reading.Valid && e.Reading.Value == 0), "zero pump retained");
        Check(entries.Exists(e=>e.Instance == 2201 && e.Reading.Value == 500), "invalid source fallback");
        Check(BoardSlots.Label(BoardSlots.Header(2401)) == "AIO", "pump label");
        Check(BoardSlots.Header(0) == 0 && BoardSlots.Header(1) == 0, "legacy fan IDs ignored");
        b = new BoardReadings();
        foreach (string bad in new[]{"Core VID","CPU Core","Actual VRM Core Input Voltage","Voltage #2","CPU Termination","CPU System Agent Voltage"})
            b.Add(BoardOrigin.Library, "bad", bad, true, 1.1);
        foreach (string bad in new[]{"Fan #1","Pump Duty","Fan Speed Ratio","CPU Fan Control","CPU Fan %","GPU Fan 1"})
            b.Add(BoardOrigin.Library, "bad", bad, false, 80);
        b.Add(BoardOrigin.Library,"bad","CPU FAN",false,-1);
        b.Add(BoardOrigin.Shared,"bad","AIO PUMP",false,30000);
        entries.Clear();
        b.Append(entries, now, false);
        Check(entries.Count == 0, "no guessing");
        b.Add(BoardOrigin.Library,"adc","Vcore",true,2.0400002);
        b.Add(BoardOrigin.Vendor,"input","Actual VRM Core Input Voltage (mV)",true,1066);
        b.Append(entries, now, false);
        Check(entries.Count==0 && b.RejectedCore && !b.HasDirectCore,"reject saturated voltage and input rail");
        b.Add(BoardOrigin.Library,"a","Vcore",true,1.1);
        b.Add(BoardOrigin.Library,"b","CPU Vcore",true,1.2);
        b.Add(BoardOrigin.Shared,"c","VCore",true,1.3);
        b.Append(entries, now, false);
        Check(entries.Count == 1 && entries[0].Instance == 8, "ambiguous library falls back");
        entries.Add(new SensorEntry(Metric.GpuVoltage, 256, new Reading(.8, Unit.Volts, Source.SensorHost, now)));
        var frame = SensorProtocol.Decode(SensorProtocol.Encode(now,false,entries.ToArray()),false,now);
        Check(frame.State == LinkState.Ready, "v1 round trip");
        Check(BoardSlots.Voltage(frame, Metric.CpuVoltage, -1, now) == 1.3, "Vcore round trip");
        Check(BoardSlots.Voltage(frame, Metric.GpuVoltage, 256, now) == .8, "selected PCI");
        Check(double.IsNaN(BoardSlots.Voltage(frame, Metric.GpuVoltage, 257, now)), "different PCI");
        Check(double.IsNaN(BoardSlots.Voltage(frame, Metric.GpuVoltage, -1, now)), "sleeping GPU");
        Check(double.IsNaN(BoardSlots.Voltage(frame, Metric.GpuVoltage, 256, now.AddSeconds(6))), "expired");
        var rail = new SensorEntry(Metric.CpuVoltage,7,new Reading(2.04,Unit.Volts,Source.SensorHost,now));
        Check(double.IsNaN(BoardSlots.Voltage(new SensorSnapshot(LinkState.Ready,new[]{rail}),Metric.CpuVoltage,-1,now)), "reject full-scale received");
        var id = Guid.NewGuid();
        var channel = new SensorChannel(id,true);
        Check(channel.Name != new SensorChannel(Guid.Empty).Name && channel.Name != new SensorChannel(id).Name, "isolated hardware endpoint");
    }

    static void Probe(string path, bool elevated)
    {
        var id = Guid.NewGuid();
        var channel = new SensorChannel(id,true);
        var reader = new SensorReader(id,true);
        var cards = Array.FindAll(Adapter.All(), a => a.Known && !a.Integrated && a.Power()==1);
        int key = cards.Length == 1 && GpuAccess.Current().Desktop ? cards[0].PciKey() : -1;
        using (var signal = key < 0 ? null : new EventWaitHandle(true, EventResetMode.ManualReset, channel.Gpu(key)))
        using (var child = Process.Start(new ProcessStartInfo(path,"--probe-hardware "+id.ToString("N")) {
            WorkingDirectory=Path.GetDirectoryName(path), UseShellExecute=true, Verb=elevated?"runas":"open",
            WindowStyle=ProcessWindowStyle.Hidden }))
        {
            long ticks = 0;
            int count = 0;
            var timer=Stopwatch.StartNew();
            while (!child.HasExited && timer.ElapsedMilliseconds < 30000)
            {
                Thread.Sleep(70);
                var frame=reader.Collect(DateTime.UtcNow);
                if(frame.State!=LinkState.Ready||frame.Entries.Length==0||ticks==frame.Entries[0].Reading.TimestampUtc.Ticks) continue;
                ticks=frame.Entries[0].Reading.TimestampUtc.Ticks;
                Console.WriteLine("Frame {0} {1}",++count,ticks);
                File.WriteAllBytes(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"sample"+count+".bin"),
                    SensorProtocol.Encode(new DateTime(ticks,DateTimeKind.Utc),false,frame.Entries));
                foreach(var e in frame.Entries)
                {
                    string label=e.Metric == Metric.FanSpeed ? BoardSlots.Label(BoardSlots.Header(e.Instance)) : e.Metric.ToString();
                    Console.WriteLine("{0} id={1} {2} {3:F3} {4}",label,e.Instance,e.Reading.Status,e.Reading.Value,e.Reading.Unit);
                    if (e.Metric==Metric.GpuVoltage) Check(e.Instance==key,"PCI mismatch");
                }
            }
            Check(child.HasExited && child.ExitCode==0 && count==10, "ten frames and clean exit");
            Check(reader.Collect(DateTime.UtcNow).State==LinkState.Offline,"probe offline");
        }
    }

    static int Main(string[] args)
    {
        try
        {
            Merge();
            if (args.Length > 0) Probe(Path.GetFullPath(args[0]),args.Length>1);
            Console.WriteLine("Passed {0} hardware checks",passed);
            return 0;
        }
        catch(Exception e) {Console.Error.WriteLine(e);return 1;}
    }
}
