using System;
using System.Reflection;
using LibreHardwareMonitor.Hardware;
using LibreHardwareMonitor.Hardware.Cpu;
using LibreHardwareMonitor.PawnIo;

namespace GlassMonitor
{
    // Called only on the SensorHost sampling thread, right after cpu.Update().
    // LHM owns the module and its scratch buffers. Never create or close a second
    // driver session. Rebind only if LHM replaces its CPU during GPU discovery.
    internal static class ThermalStatus
    {
        const uint PackageThermStatus = 0x1B1;
        static IHardware bound;
        static IntelMsr reader;
        static GroupAffinity affinity;
        static ISensor package;
        internal static string Reason { get; private set; }

        internal static bool Supported(uint[,] data)
        {
            return data != null && data.GetLength(0) > 6 && data.GetLength(1) > 0 &&
                (data[6, 0] & (1u << 6)) != 0;
        }

        static void Bind(IHardware cpu)
        {
            bound = cpu;
            reader = null;
            package = null;
            Reason = "unsupported CPU";
            var processor = cpu as GenericCpu;
            if (processor == null || !processor.HasModelSpecificRegisters ||
                cpu.GetType() != typeof(IHardware).Assembly.GetType("LibreHardwareMonitor.Hardware.Cpu.IntelCpu")) return;
            var first = processor.CpuId[0][0];
            Reason = "no Intel package thermal management";
            if (first.Vendor != Vendor.Intel || !Supported(first.Data) || first.Affinity.Mask == 0) return;

            // LHM 0.9.6 publishes the temperature but not the flags from that
            // register. Fail closed if an upstream change breaks this binding.
            const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
            Reason = "LHM thermal reader unavailable";
            var module = cpu.GetType().GetField("_pawnModule", flags);
            var sensor = cpu.GetType().GetField("_packageTemperature", flags);
            if (module == null || sensor == null) return;
            package = sensor.GetValue(cpu) as ISensor;
            if (package == null) return;
            affinity = first.Affinity;
            reader = module.GetValue(cpu) as IntelMsr;
        }

        // Intel SDM, Package Level Thermal Management: bit 0 is the live
        // package thermal signal, bit 1 is sticky since reset or last clear.
        // Never write/clear the log or count it as a new event. Bits 2..3 are
        // external assertions, not proof of the package's own thermal event.
        internal static int Decode(uint low)
        {
            // Match LHM's conservative temperature-sample check, including
            // rejecting an empty response. No temperature or frequency inference.
            if ((low & 0x80000000u) == 0 || low == uint.MaxValue) return -1;
            return (int)(low & 3);
        }

        internal static int? Margin(uint low)
        {
            return Decode(low) < 0 ? (int?)null : (int)((low >> 16) & 127);
        }

        internal static int Read(IHardware cpu, out int? margin)
        {
            margin = null;
            try
            {
                if (cpu == null || !ReferenceEquals(cpu, bound)) Bind(cpu);
                if (reader == null) return -1;
                Reason = "no fresh package sample";
                if (!package.Min.HasValue || !package.Value.HasValue) return -1;
                uint low, high;
                Reason = "package status read failed";
                if (!reader.ReadMsr(PackageThermStatus, out low, out high, affinity)) return -1;
                int result = Decode(low);
                margin = Margin(low);
                Reason = result < 0 ? "invalid package sample" : "ok";
                return result;
            }
            catch (Exception)
            {
                Reason = "package status unavailable";
                return -1;
            }
        }
    }
}
