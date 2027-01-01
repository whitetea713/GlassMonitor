using System;
using System.Reflection;
using GlassMonitor;
using LibreHardwareMonitor.Hardware;
using LibreHardwareMonitor.PawnIo;

// No Computer, device, driver session or hardware samples required.
internal static class ThermalStatusTest
{
    static void Check(bool result, string name)
    {
        if (!result) throw new Exception(name);
    }

    internal static void CheckSignals()
    {
        var intel = typeof(IHardware).Assembly.GetType("LibreHardwareMonitor.Hardware.Cpu.IntelCpu", true);
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        Check(intel.GetField("_pawnModule", flags).FieldType == typeof(IntelMsr) &&
            typeof(ISensor).IsAssignableFrom(intel.GetField("_packageTemperature", flags).FieldType),
            "LHM thermal reader contract changed");
        var data = new uint[7, 4];
        data[6, 0] = 1; // Per-core DTS alone does not imply package thermal status.
        Check(!ThermalStatus.Supported(null) && !ThermalStatus.Supported(new uint[6, 4]) &&
            !ThermalStatus.Supported(new uint[7, 0]) && !ThermalStatus.Supported(data), "unsupported CPUID");
        data[6, 0] |= 64;
        Check(ThermalStatus.Supported(data), "package thermal capability");
        int? margin;
        Check(ThermalStatus.Read(null, out margin) == -1 && !margin.HasValue && ThermalStatus.Reason == "unsupported CPU", "missing hardware");
        Check(ThermalStatus.Decode(0) == -1 && ThermalStatus.Decode(3) == -1 &&
            ThermalStatus.Decode(uint.MaxValue) == -1, "invalid response");
        Check(ThermalStatus.Decode(0x80000000) == 0, "zero thermal margin is not evidence of throttling");
        Check(ThermalStatus.Margin(0x80000000) == 0 && ThermalStatus.Margin(0x801F0001) == 31 &&
            !ThermalStatus.Margin(0x1F0001).HasValue, "package temperature headroom");
        Check(ThermalStatus.Decode(0x80000C0C) == 0, "ignore external thermal and power limits");
        for (int i = 0; i < 4; i++)
            Check(ThermalStatus.Decode(0x801F0000u | (uint)i) == i, "live and sticky flags " + i);
        Console.WriteLine("PASS LHM binding, thermal capability, missing data, live vs sticky package thermal events");
    }
}
