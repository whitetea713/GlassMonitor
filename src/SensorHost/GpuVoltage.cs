using System;
using System.Collections.Generic;
using System.Security.AccessControl;
using System.Threading;
using LibreHardwareMonitor.Hardware;

namespace GlassMonitor
{
    // LHM enumerates a vendor group at a time. Decline ambiguous or sleeping configurations.
    internal sealed class GpuVoltage
    {
        readonly SensorChannel channel;
        Adapter target;
        DateTime rescan, retry;
        int previous = -1, active = -1;

        public GpuVoltage(SensorChannel channel) { this.channel = channel; }

        internal static Adapter Single(Adapter[] cards)
        {
            Adapter only = null;
            foreach (var card in cards)
            {
                if (!card.Known) return null;
                if (card.Integrated && card.Vendor == 3) continue;
                if (card.Integrated || only != null || (card.Vendor != 1 && card.Vendor != 2)) return null;
                only = card;
            }
            return only;
        }

        bool Wanted(int pci)
        {
            EventWaitHandle signal;
            if (!EventWaitHandle.TryOpenExisting(channel.Gpu(pci), EventWaitHandleRights.Synchronize, out signal)) return false;
            using (signal) return signal.WaitOne(0);
        }

        int Selected(bool desktop)
        {
            if (!desktop) { Diagnostics.Summary("GPU.LHM skipped: desktop policy not met"); return -1; }
            if (DateTime.UtcNow < retry) { Diagnostics.Summary("GPU.LHM skipped: error backoff"); return -1; }
            if (DateTime.UtcNow >= rescan)
            {
                target = Single(Adapter.All());
                rescan = DateTime.UtcNow.AddSeconds(20);
            }
            if (target == null) { Diagnostics.Summary("GPU.LHM skipped: no unique eligible adapter"); return -1; }
            if (target.Power() != 1) { Diagnostics.Summary("GPU.LHM skipped: adapter inactive or power state unknown"); return -1; }
            int key = target.PciKey();
            if (key < 0) { Diagnostics.Summary("GPU.LHM skipped: no device key"); return -1; }
            if (!Wanted(key)) { Diagnostics.Summary("GPU.LHM skipped: no active client request"); return -1; }
            return key;
        }

        // The already-selected device is updated once per normal tick. A missing
        // fan in this group says nothing about platform-controlled cooling.
        static void DescribeFans(IHardware gpu, bool reset)
        {
            try
            {
                string source = gpu.HardwareType == HardwareType.GpuNvidia ? "GPU.LHM.NVIDIA" : "GPU.LHM.AMD";
                int fans = 0, controls = 0;
                foreach (var sensor in gpu.Sensors)
                {
                    if (sensor.SensorType == SensorType.Control) { controls++; continue; }
                    if (sensor.SensorType != SensorType.Fan) continue;
                    fans++;
                    Diagnostics.ObservedFan(source, sensor.Index, sensor.Name, sensor.Value, reset && sensor.Min.HasValue);
                }
                Diagnostics.Summary(source + " fans=" + fans + " controlsExcluded=" + controls +
                    (fans == 0 ? " no fan sensors exposed" : " diagnostic only"));
            }
            catch (Exception e) { Diagnostics.Fault("gpu-fan-diagnostic", e); }
        }

        // Run after CPU acquisition. Enabling the GPU group without LHM's CPU
        // group avoids its implicit Intel iGPU enumeration. Re-prime CPU for the next tick.
        public void Append(Computer computer, List<SensorEntry> batch, DateTime utc, bool desktop, bool trace)
        {
            try
            {
                int key = Selected(desktop);
                bool stable = previous == key && key >= 0;
                previous = key;
                if (computer.IsGpuEnabled && (!stable || key != active))
                {
                    computer.IsGpuEnabled = false;
                    active = -1;
                }
                if (!stable)
                {
                    if (key >= 0) Diagnostics.Summary("GPU.LHM skipped: warming up");
                    return;
                }
                if (!GpuAccess.Current().Desktop || target.Power() != 1 || !Wanted(key))
                { Diagnostics.Summary("GPU.LHM skipped: power state or request changed"); return; }
                if (!computer.IsGpuEnabled)
                {
                    target = Single(Adapter.All());
                    if (target == null || target.PciKey() != key || target.Power() != 1 ||
                        !GpuAccess.Current().Desktop || !Wanted(key))
                    { Diagnostics.Summary("GPU.LHM skipped: device or eligibility changed"); return; }
                    computer.IsCpuEnabled = false;
                    try { computer.IsGpuEnabled = true; }
                    finally
                    {
                        computer.IsCpuEnabled = true;
                        foreach (var item in computer.Hardware)
                            if (item.HardwareType == HardwareType.Cpu) item.Update();
                    }
                    active = key;
                }
                IHardware gpu = null;
                foreach (var h in computer.Hardware)
                {
                    if (h.HardwareType != HardwareType.GpuNvidia && h.HardwareType != HardwareType.GpuAmd) continue;
                    if (gpu != null || (h.HardwareType == HardwareType.GpuNvidia) != (target.Vendor == 1))
                    { Diagnostics.Summary("GPU.LHM skipped: ambiguous adapter"); return; }
                    gpu = h;
                }
                if (gpu == null) { Diagnostics.Summary("GPU.LHM skipped: no matching hardware"); return; }
                if (target.Power() != 1 || !Wanted(key))
                { Diagnostics.Summary("GPU.LHM skipped: no longer active or selected"); return; }
                bool capture = Diagnostics.Active, reset = true;
                foreach (var s in gpu.Sensors)
                {
                    if (s.SensorType == SensorType.Voltage) s.ResetMin();
                    // Reset only a private in-memory minimum. A retained Value is not a new sample.
                    else if (capture && s.SensorType == SensorType.Fan)
                        try { s.ResetMin(); }
                        catch (Exception e) { reset = false; Diagnostics.Fault("gpu-fan-freshness", e); }
                }
                gpu.Update();
                if (capture) DescribeFans(gpu, reset);
                ISensor voltage = null;
                foreach (var s in gpu.Sensors)
                {
                    if (Diagnostics.Active && s.SensorType == SensorType.Voltage)
                        Diagnostics.Raw("GPU.LHM." + s.Index, s.Name, s.Value ?? float.NaN, "V",
                            s.Name != "GPU Core Voltage" && s.Name != "GPU Core" ? "not mapped" :
                            !s.Min.HasValue ? "no fresh sample" : !BoardSlots.ValidCore(s.Value ?? float.NaN) ? "invalid" : "candidate");
                    if (s.SensorType != SensorType.Voltage || (s.Name != "GPU Core Voltage" && s.Name != "GPU Core")) continue;
                    if (voltage != null) { Diagnostics.Note("GPU voltage: ambiguous"); return; }
                    voltage = s;
                }
                if (voltage == null || !voltage.Min.HasValue || !voltage.Value.HasValue) return;
                double value = voltage.Value.Value;
                if (!BoardSlots.ValidCore(value) || target.Power() != 1 || target.PciKey() != key) return;
                batch.Add(new SensorEntry(Metric.GpuVoltage, (ushort)key, new Reading(value, Unit.Volts, Source.SensorHost, utc)));
                if (trace) Console.WriteLine("{0} | {1} | {2} V", voltage.Identifier, voltage.Name, value);
            }
            catch (Exception e)
            {
                Diagnostics.Summary("GPU.LHM provider error; see host events");
                Diagnostics.Fault("gpu-voltage", e);
                previous = -1;
                retry = DateTime.UtcNow.AddSeconds(30);
                System.Diagnostics.Trace.WriteLine(e.Message);
            }
        }
    }
}
