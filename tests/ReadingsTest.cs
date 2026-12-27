using System;
using GlassMonitor;

class ReadingsTest
{
    static void Require(bool ok, string label)
    {
        if (!ok) throw new InvalidOperationException(label);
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
        Console.WriteLine("PASS sensor values, freshness, GPU power policy");
    }
}
