using System;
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
        Console.WriteLine("Passed {0} reading and GPU policy checks", count);
    }
}
