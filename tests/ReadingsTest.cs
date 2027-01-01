using System;
using System.Text;
using GlassMonitor;

class ReadingsTest
{
    static int count;
    static void Require(bool ok, string label)
    {
        count++;
        if (!ok) throw new InvalidOperationException(label);
    }

    static Glass.Frame Frame(string id, bool integrated, int state, double load)
    {
        return new Glass.Frame
        {
            card = new Adapter { Id = id, Counter = id, Node = 12, Known = true, Integrated = integrated },
            power = state, unified = integrated, details = null,
            Usage = new Reading(load, Unit.Percent, Source.Pdh, DateTime.UtcNow),
            Used = default(Reading), Limit = default(Reading)
        };
    }

    static void Selection()
    {
        var desktop = new GpuAccess.Profile(1, 1, 128, 0);
        var ac = new GpuAccess.Profile(2, 1, 1, 0);
        var battery = new GpuAccess.Profile(2, 0, 1, 0);
        Require(desktop.Desktop && !desktop.Economy, "desktop profile");
        Require(!ac.Desktop && !ac.Economy, "AC laptop passive");
        Require(!battery.Desktop && battery.Economy, "battery economy");
        Require(new GpuAccess.Profile(1, 1, 128, 1).Economy, "saver economy");
        Require(new GpuAccess.Profile(0, 255, 255, 0).Economy, "unknown AC economy");
        var selector = new Glass.GpuSelection();
        var igpu = Frame("i", true, 1, 1);
        var idle = Frame("d", false, 1, 0);
        var sleep = Frame("d", false, 4, 99);
        var busy = Frame("d", false, 1, 85);
        var unknown = Frame("d", false, 0, 95);
        var pair = new[]{idle, igpu};
        Require(selector.Select(pair, null, "", ac, false) == igpu, "laptop idle");
        Require(selector.Select(pair, null, "", desktop, false) == igpu, "idle hybrid avoids keeping discrete active");
        Require(selector.Select(new[]{unknown,igpu}, null, "", ac, false) == igpu, "unknown vs D0");
        Require(selector.Select(new[]{sleep,igpu}, busy, "", desktop, false) == igpu, "sleep immediate switch");
        Require(selector.Select(new[]{sleep,igpu}, igpu, "D", ac, true) == sleep, "manual sleeping pin");
        Require(selector.Select(new[]{igpu}, sleep, "d", ac, false) == igpu, "unplug fallback");
        Require(selector.Select(pair, igpu, "d", ac, false) == idle, "replug restore");
        Require(selector.Select(new Glass.Frame[0], igpu, "", battery, false) == null, "empty inventory");
        Require(selector.Select(new[]{Frame("d",false,1,4),igpu}, null, "", battery, false) == igpu, "small background load");
        var working = new[]{busy, igpu};
        for (int i = 1; i <= 4; i++)
            Require(selector.Select(working, igpu, "", ac, false) == (i == 4 ? busy : igpu), "AC hysteresis");
        Require(selector.Select(working, igpu, "", battery, false) == igpu &&
                selector.Select(working, igpu, "", battery, false) == busy, "battery hysteresis");
        var close = Frame("second",false,1,87);
        for (int i = 0; i < 5; i++)
            Require(selector.Select(new[]{close,busy}, busy, "", desktop, false) == busy, "near tie");
        busy.Usage = new Reading(85, Unit.Percent, Source.Pdh, idle.Usage.TimestampUtc.AddSeconds(1));
        Require(Glass.GpuSelection.Confirmed(idle,busy), "two D0 observations");
        Require(!Glass.GpuSelection.Confirmed(null,busy) && !Glass.GpuSelection.Confirmed(sleep,busy) &&
                !Glass.GpuSelection.Confirmed(unknown,busy) && !Glass.GpuSelection.Confirmed(igpu,busy), "no first or mixed bind");
        Require(!Glass.GpuSelection.Confirmed(idle,idle), "do not count the same observation twice");
        busy.card.Counter = "replacement";
        Require(!Glass.GpuSelection.Confirmed(idle,busy), "LUID change");
        busy.card.Counter = idle.card.Counter;
        busy.Usage = new Reading(40, Unit.Percent, Source.Pdh, idle.Usage.TimestampUtc.AddSeconds(8));
        Require(!Glass.GpuSelection.Confirmed(idle,busy), "resume gap");
    }

    static string Report(NvmlFans fans)
    {
        var details = new GpuDetails(DateTime.UtcNow, 1.8, 48, 60, double.NaN) { Fans = fans };
        var report = new StringBuilder();
        details.AppendFanDiagnostics(report);
        return report.ToString();
    }

    static void FanDiagnostics()
    {
        var fans = new NvmlFans();
        Require(fans.Begin(0, 3) && fans.Record(0, 0) && fans.Record(0, 1520) && fans.Record(0, 29999),
            "valid driver RPM range");
        string report = Report(fans);
        Require(report.Contains("NVML fan count code=0 value=3 result=ok") &&
                report.Contains("NVML fan[0] code=0 driverExpectedRpm=0 result=ok") &&
                report.Contains("NVML fan[1] code=0 driverExpectedRpm=1520 result=ok") &&
                report.Contains("NVML fan[2] code=0 driverExpectedRpm=29999 result=ok"), "individual RPM snapshot");
        fans = new NvmlFans();
        Require(fans.Begin(0, 3) && fans.Record(0, 810) && !fans.Record(3, 9999), "stop at failed speed");
        report = Report(fans);
        Require(report.Contains("fan count code=0 value=3") && report.Contains("fan[0] code=0 driverExpectedRpm=810") &&
                report.Contains("fan[1] code=3 driverExpectedRpm=N/A result=rpm-query-failed") &&
                report.Contains("fan[2] code=not-queried") && !report.Contains("9999"), "failure distinct from skipped");
        fans = new NvmlFans();
        Require(fans.Begin(0, 2) && !fans.Record(0, 30000) &&
            Report(fans).Contains("driverExpectedRpm=30000 result=rpm-out-of-range"), "rejected RPM retained");
        fans = new NvmlFans();
        Require(!fans.Begin(0, 0) && Report(fans).Contains("value=0 result=no-fans-reported"), "no fans reported");
        Require(!fans.Begin(3, 5) && Report(fans).Contains("code=3 value=N/A result=count-query-failed") &&
                !Report(fans).Contains("fan["), "count failure has no fan output");
        Require(!fans.Begin(0, uint.MaxValue) && Report(fans).Contains("count-out-of-range") &&
                !Report(fans).Contains("fan["), "invalid count bounded");
        Require(!fans.Begin(-1, 0) && Report(fans).Contains("count-api-missing"), "count entry point absent");
        Require(fans.Begin(0, 2) && !fans.Record(-1, 0) && Report(fans).Contains("rpm-api-missing"),
            "RPM entry point absent");
        Require(Report(new NvmlFans { Cached = NvmlFans.MissingApi.Count }).Contains("cached-count-api-missing") &&
                Report(new NvmlFans { Cached = NvmlFans.MissingApi.Rpm }).Contains("cached-rpm-api-missing"),
            "cached API absence distinct from a fresh call");
        fans = new NvmlFans();
        Require(fans.Begin(0, 32), "upper fan count accepted");
        for (uint i = 0; i < 32; i++) fans.Record(0, 1000 + i);
        Require(Report(fans).Contains("fan[31] code=0 driverExpectedRpm=1031 result=ok"), "bounded overflow storage");
        using (var driver = new Nvml())
        {
            string reason;
            Require(driver.Read(null, 1, 1, out reason) == null && reason == "adapter-unresolved", "absent adapter");
            Require(driver.Read(new Adapter { Vendor = 1 }, 4, 1, out reason) == null && reason == "not-active",
                "sleeping NVML guard");
            Require(driver.Read(new Adapter { Vendor = 2 }, 1, 1, out reason) == null && reason == "other-vendor",
                "non-NVIDIA NVML guard");
        }
    }

    static void Main()
    {
        var now = DateTime.UtcNow;
        var details = new GpuDetails(now, 1.8, 48, double.NaN, 0);
        Require(details.Clock.Valid && details.Clock.Unit == Unit.GHz && details.Clock.Value == 1.8, "clock");
        Require(details.Temperature.Source == Source.Nvml && details.Temperature.TimestampUtc == now, "origin");
        Require(details.Power.Status == Status.Unavailable && details.Power.Unit == Unit.Watts, "unsupported power");
        Require(details.Fan.Valid && details.Fan.Value == 0 && details.Fan.Unit == Unit.Rpm, "stopped fan");
        var old = details.Fan.At(now.AddSeconds(6));
        Require(old.Status == Status.Stale && !old.Valid && old.TimestampUtc == now && double.IsNaN(old.Value), "expiry");
        Require(!new Reading(double.PositiveInfinity, Unit.GiB, Source.Pdh, now).Valid, "nonfinite");
        var sleeping = new Reading(0, Unit.Percent, Source.Pdh, now, Status.Sleeping);
        Require(!sleeping.Valid && double.IsNaN(sleeping.Value), "sleep is not zero load");

        var card = new Adapter { Known = true, Vendor = 1 };
        Require(GpuAccess.Allowed(card, 1, 1, 1, 1, 128, 0), "desktop");
        foreach (int state in new[] { 0, 2, 3, 4 })
            Require(!GpuAccess.Allowed(card, state, 1, 1, 1, 128, 0), "unknown or low power");
        Require(!GpuAccess.Allowed(card, 1, 2, 1, 1, 128, 0), "multiple NVIDIA adapters");
        Require(!GpuAccess.Allowed(card, 1, 1, 2, 1, 128, 0), "mobile platform");
        Require(!GpuAccess.Allowed(card, 1, 1, 1, 0, 128, 0), "AC disconnected");
        Require(!GpuAccess.Allowed(card, 1, 1, 1, 1, 1, 0), "battery");
        Require(!GpuAccess.Allowed(card, 1, 1, 1, 1, 128, 1), "power saver");
        card.Known = false;
        Require(!GpuAccess.Allowed(card, 1, 1, 1, 1, 128, 0), "unknown type");
        card.Known = true;
        card.Integrated = true;
        Require(!GpuAccess.Allowed(card, 1, 1, 1, 1, 128, 0), "integrated");
        card.Integrated = false;
        card.Vendor = 2;
        Require(!GpuAccess.Allowed(card, 1, 1, 1, 1, 128, 0), "different vendor");
        Selection();
        FanDiagnostics();
        Console.WriteLine("Passed {0} reading and GPU policy checks", count);
    }
}
