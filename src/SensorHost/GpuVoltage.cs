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
            if (!desktop) { Diagnostics.Note("GPU voltage skipped: desktop policy not met"); return -1; }
            if (DateTime.UtcNow < retry) { Diagnostics.Note("GPU voltage: error backoff"); return -1; }
            if (DateTime.UtcNow >= rescan)
            {
                target = Single(Adapter.All());
                rescan = DateTime.UtcNow.AddSeconds(20);
            }
            if (target == null) { Diagnostics.Note("GPU voltage: no unique eligible adapter"); return -1; }
            if (target.Power() != 1) { Diagnostics.Note("GPU voltage: not active or unknown"); return -1; }
            int key = target.PciKey();
            return key >= 0 && Wanted(key) ? key : -1;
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
                if (!stable) { Diagnostics.Note(key < 0 ? "GPU voltage: no active request" : "GPU voltage: warming up"); return; }
                if (!GpuAccess.Current().Desktop || target.Power() != 1 || !Wanted(key)) return;
                if (!computer.IsGpuEnabled)
                {
                    target = Single(Adapter.All());
                    if (target == null || target.PciKey() != key || target.Power() != 1 ||
                        !GpuAccess.Current().Desktop || !Wanted(key)) return;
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
                    if (gpu != null || (h.HardwareType == HardwareType.GpuNvidia) != (target.Vendor == 1)) return;
                    gpu = h;
                }
                if (gpu == null || target.Power() != 1 || !Wanted(key)) return;
                foreach (var s in gpu.Sensors) if (s.SensorType == SensorType.Voltage) s.ResetMin();
                gpu.Update();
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
                Diagnostics.Fault("gpu-voltage", e);
                previous = -1;
                retry = DateTime.UtcNow.AddSeconds(30);
                System.Diagnostics.Trace.WriteLine(e.Message);
            }
        }
    }
}
