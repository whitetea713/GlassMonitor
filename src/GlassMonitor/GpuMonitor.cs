using System;
using System.Windows;
using System.Runtime.InteropServices;
using System.Threading;

namespace GlassMonitor
{
    internal partial class Glass : Window
    {
        // Basic mode uses Windows GPU counters on every device.
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        static extern uint PdhGetFormattedCounterArrayW(IntPtr c, uint flags, ref int bytes, out int count, IntPtr buffer);
        class Passive : ICollector<Frame[]>
        {
            IntPtr q, engine, dedicated, shared;
            Adapter[] cards = new Adapter[0];
            int scan, reset, misses;
            DateTime retry, reopen;

            static bool Usable(int status, double value)
            {
                return (status == 0 || status == 1) && value >= 0 && !double.IsInfinity(value);
            }

            IntPtr Add(string path)
            {
                IntPtr handle;
                if (PdhAddEnglishCounterW(q, path, IntPtr.Zero, out handle) == 0) return handle;
                retry = DateTime.UtcNow.AddMinutes(1);
                return IntPtr.Zero;
            }
            public bool Economy;
            public bool RefreshPending { get { return Volatile.Read(ref reset) != 0; } }
            public void Reset()
            {
                Interlocked.Exchange(ref reset, 1);
            }

            public void Close()
            {
                if (q != IntPtr.Zero)
                    PdhCloseQuery(q);
                q = engine = dedicated = shared = IntPtr.Zero;
            }

            void Open()
            {
                if (DateTime.UtcNow < reopen) return;
                if (retry != DateTime.MinValue && DateTime.UtcNow >= retry) Close();
                if (q != IntPtr.Zero)
                    return;
                if (PdhOpenQueryW(null, IntPtr.Zero, out q) != 0)
                {
                    q = IntPtr.Zero;
                    return;
                }

                retry = DateTime.MinValue;
                engine = Add(@"\GPU Engine(*)\Utilization Percentage");
                dedicated = Add(@"\GPU Adapter Memory(*)\Dedicated Usage");
                shared = Add(@"\GPU Adapter Memory(*)\Shared Usage");
            }

            // The instance name is valid only during the synchronous callback.
            void Values(IntPtr counter, Action<IntPtr, double> consume)
            {
                if (counter == IntPtr.Zero)
                    return;
                int size = 0, count;
                PdhGetFormattedCounterArrayW(counter, 0x8200, ref size, out count, IntPtr.Zero);
                if (size <= 0 || size > 8388608)
                    return;
                var buffer = Marshal.AllocHGlobal(size);
                try
                {
                    if (PdhGetFormattedCounterArrayW(counter, 0x8200, ref size, out count, buffer) != 0)
                        return;
                    for (int i = 0; i < count && i < size / 24; i++)
                    {
                        var p = IntPtr.Add(buffer, 24 * i);
                        double value = BitConverter.Int64BitsToDouble(Marshal.ReadInt64(p, 16));
                        var instance = Marshal.ReadIntPtr(p);
                        if (instance != IntPtr.Zero && Usable(Marshal.ReadInt32(p, 8), value))
                            consume(instance, value);
                    }
                }
                finally
                {
                    Marshal.FreeHGlobal(buffer);
                }
            }

            public Frame[] Collect(DateTime utc)
            {
                bool refresh = Interlocked.Exchange(ref reset, 0) != 0;
                if (refresh) { Close(); reopen = DateTime.MinValue; }
                if (refresh || scan-- <= 0)
                {
                    var next = Adapter.All();
                    misses = next.Length == 0 ? Math.Min(3, misses + 1) : 0;
                    scan = misses == 1 ? 2 : misses == 2 ? 5 : Economy ? 59 : 29;
                    Array.Sort(next, (a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Id, b.Id));
                    cards = next;
                }

                var frames = new Frame[cards.Length];
                int awake = 0;
                for (int i = 0; i < cards.Length; i++)
                {
                    Adapter c = cards[i];
                    bool uma = c.Integrated || c.Dedicated <= 0;
                    frames[i] = new Frame
                    {
                        card = c,
                        power = c.Power(),
                        unified = uma,
                        Limit = new Reading(uma ? c.Shared : c.Dedicated, Unit.GiB, Source.DxCore, utc)
                    };
                    var status = frames[i].asleep ? Status.Sleeping : Status.Unavailable;
                    frames[i].Usage = new Reading(double.NaN, Unit.Percent, Source.Pdh, utc, status);
                    frames[i].Used = new Reading(double.NaN, Unit.GiB, Source.Pdh, utc, status);
                    if (!frames[i].asleep)
                        awake++;
                }

                if (awake == 0)
                {
                    Close();
                    return frames;
                }

                if (utc < reopen) return frames;
                Open();
                if (q == IntPtr.Zero || PdhCollectQueryData(q) != 0)
                {
                    Close();
                    reopen = utc.AddSeconds(5);
                    return frames;
                }

                var totals = new System.Collections.Generic.Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
                // PDH returns many idle process/engine pairs. Keep one confirmed
                // zero per awake adapter, never synthesize zero for missing data.
                int waiting = awake;
                Values(engine, delegate (IntPtr instance, double n)
                {
                    if (n == 0 && waiting == 0) return;
                    string name = Marshal.PtrToStringUni(instance);
                    int i = name.IndexOf("luid_", StringComparison.OrdinalIgnoreCase);
                    if (i < 0)
                        return;
                    if (n == 0)
                    {
                        foreach (var f in frames)
                        {
                            if (f.asleep || f.Usage.Valid) continue;
                            string prefix = f.card.Counter + "_eng_";
                            if (string.Compare(name, i, prefix, 0, prefix.Length, StringComparison.OrdinalIgnoreCase) != 0) continue;
                            f.Usage = new Reading(0, Unit.Percent, Source.Pdh, utc);
                            waiting--;
                        }
                        return;
                    }
                    int end = name.IndexOf("_engtype_", StringComparison.OrdinalIgnoreCase);
                    string key = end > i ? name.Substring(i, end - i) : name.Substring(i);
                    double sum;
                    totals.TryGetValue(key, out sum);
                    totals[key] = sum + n;
                });
                foreach (var f in frames)
                {
                    if (f.asleep)
                        continue;
                    foreach (var pair in totals)
                        if (pair.Key.StartsWith(f.card.Counter + "_eng_", StringComparison.OrdinalIgnoreCase))
                            f.Usage = new Reading(Math.Min(100, Math.Max(f.Usage.Valid ? f.Usage.Value : 0, pair.Value)), Unit.Percent, Source.Pdh, utc);
                }
                ReadMemory(frames, false, utc);
                ReadMemory(frames, true, utc);
                return frames;
            }

            void ReadMemory(Frame[] frames, bool unified, DateTime utc)
            {
                if (!Array.Exists(frames, f => !f.asleep && f.unified == unified)) return;
                Values(unified ? shared : dedicated, delegate (IntPtr instance, double n)
                {
                    string name = Marshal.PtrToStringUni(instance);
                    foreach (var f in frames)
                        if (!f.asleep && f.unified == unified && name.Equals(f.card.Counter, StringComparison.OrdinalIgnoreCase))
                            f.Used = new Reading(n / 1073741824.0, Unit.GiB, Source.Pdh, utc);
                });
            }
        }

        readonly Passive passive = new Passive();
        readonly Nvml nvml = new Nvml();
        int missingFanTicks;
        readonly Fan gpuFan = new Fan { name = "GPU" };
        readonly System.Collections.Generic.SortedDictionary<int, Fan> boardFans =
            new System.Collections.Generic.SortedDictionary<int, Fan>();

        readonly System.Collections.Generic.List<int> expiredFans = new System.Collections.Generic.List<int>();

        // A pump header can report zero even when no pump is connected.
        readonly System.Collections.Generic.HashSet<int> activePumps = new System.Collections.Generic.HashSet<int>();

        // Retain only the last immutable input for the on-demand display explanation.
        SensorSnapshot displayedFanFrame;
        void UpdateFans(SensorSnapshot frame, DateTime utc, GpuDetails details)
        {
            displayedFanFrame = frame;
            if (details != null && details.Fan.At(utc).Valid)
            {
                gpuFan.speed = details.Fan.Value;
                missingFanTicks = 0;
            }
            else
            {
                gpuFan.speed = double.NaN;
                if (missingFanTicks < 25) missingFanTicks++;
            }
            bool showGpu = !double.IsNaN(gpuFan.speed) || (fansShown.Contains(gpuFan) && missingFanTicks < 25);
            if (frame != null)
            {
                foreach (var fan in boardFans.Values) fan.speed = double.NaN;
                foreach (var entry in frame.Entries)
                {
                    int slot = BoardSlots.Header(entry.Instance);
                    var r = entry.Reading.At(utc);
                    if (entry.Metric != Metric.FanSpeed || slot == 0 || r.Source != Source.SensorHost ||
                        r.Unit != Unit.Rpm || !r.Valid || r.Value < 0 || r.Value >= 30000) continue;
                    if (slot >= 400)
                    {
                        if (r.Value > 0) activePumps.Add(slot);
                        else if (!activePumps.Contains(slot)) continue;
                    }
                    Fan fan;
                    if (!boardFans.TryGetValue(slot, out fan))
                        boardFans.Add(slot, fan = new Fan { name = BoardSlots.Label(slot) });
                    fan.speed = r.Value;
                    fan.lastSeen = r.TimestampUtc;
                }
                expiredFans.Clear();
                foreach (var pair in boardFans)
                    if (utc - pair.Value.lastSeen > Reading.Lifetime || utc < pair.Value.lastSeen)
                        expiredFans.Add(pair.Key);
                foreach (var id in expiredFans) boardFans.Remove(id);
            }
            fansShown.Clear();
            foreach (var pair in boardFans)
            {
                if (showGpu && pair.Key >= 300) { fansShown.Add(gpuFan); showGpu = false; }
                fansShown.Add(pair.Value);
            }
            if (showGpu) fansShown.Add(gpuFan);
        }
        Frame[] devices = new Frame[0];
        Frame current;
        string chosen = "";
        readonly GpuSelection selection = new GpuSelection();
        GpuAccess.Profile profile;
        bool skipPoll;
        bool pending;
        // The worker owns native handles while collecting, never while waiting for the dispatcher.
        int gpuState; // idle, collecting, closed
        void ReleaseGpu()
        {
            passive.Close();
            nvml.Dispose();
        }

        void CloseGpu()
        {
            if (Interlocked.Exchange(ref gpuState, 2) == 0) ReleaseGpu();
        }
        DateTime lastGpu = DateTime.MinValue;
        void PollAdapters()
        {
            if (pending)
                return;
            if (skipPoll && !passive.RefreshPending)
            {
                skipPoll = false;
                return;
            }
            if (Interlocked.CompareExchange(ref gpuState, 1, 0) != 0) return;
            pending = true;
            // Capture the UI selection. A late result stays on its own adapter frame.
            string selected = current == null ? chosen : current.card.Id;
            var previous = current;
            var requested = chosen;
            ThreadPool.QueueUserWorkItem(delegate
            {
                Frame[] next = null;
                var supply = new GpuAccess.Profile(0, 255, 255, 1);
                try
                {
                    supply = GpuAccess.Current();
                    passive.Economy = supply.Economy;
                    next = passive.Collect(DateTime.UtcNow);
                    var target = Array.Find(next, x => x.card.Id == selected);
                    int nvidiaCount = 0;
                    foreach (var device in next)
                        if (device.card.Vendor == 1) nvidiaCount++;
                    // Two consecutive, matching D0 observations before any vendor access.
                    string skip = !supply.Desktop ? "desktop policy not met" :
                        passive.RefreshPending ? "adapter refresh" :
                        !GpuSelection.Confirmed(previous, target) ? "awaiting two active observations" : null;
                    if (skip != null)
                    {
                        if (target != null) target.NvmlSkip = skip;
                        nvml.Dispose();
                    }
                    else
                    {
                        target.details = nvml.Read(target.card, target.power, nvidiaCount, out target.NvmlSkip);
                        if (enhanced != null && target.card.Known && !target.card.Integrated &&
                            (target.card.Vendor == 1 || target.card.Vendor == 2))
                            target.VoltageKey = target.card.PciKey();
                    }
                }
                catch (Exception e) { Diagnostics.Fault("gpu-poll", e); ReleaseGpu(); }
                finally
                {
                    if (Interlocked.CompareExchange(ref gpuState, 0, 1) == 2) ReleaseGpu();
                }

                if (Volatile.Read(ref gpuState) == 2 || Dispatcher.HasShutdownStarted) return;

                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (gpuState == 2) return;
                    pending = false;
                    if (chosen != requested)
                    {
                        // A poll that started before a manual change targeted another adapter.
                        skipPoll = false;
                        PollAdapters();
                        return;
                    }
                    profile = supply;
                    skipPoll = supply.Economy;
                    if (next != null && (next.Length > 0 || devices.Length == 0 || DateTime.UtcNow - lastGpu > Reading.Lifetime))
                    {
                        devices = next;
                        if (next.Length > 0)
                            lastGpu = DateTime.UtcNow;
                        SelectCard(false);
                    }
                }));
            });
        }

        void SelectCard(bool manual)
        {
            var best = selection.Select(devices, current, chosen, profile, manual);
            bool changed = !GpuSelection.Same(current, best);
            current = best;
            if (enhanced != null) enhanced.SelectGpu(current == null ? -1 : current.VoltageKey);
            if (changed)
            {
                fansShown.Remove(gpuFan);
                gpuVoltage = double.NaN;
                missingFanTicks = 0;
                for (int i = 0; i < 60; i++)
                    graphics[i] = -1;
                gpuGHz = double.NaN;
                temp = power = "";
                vram = vramMax = 0;
                showVram = current != null && !current.asleep;
                memoryWait = 0;
                Video(DateTime.UtcNow, null);
            }

            if (current != null && current.asleep)
            {
                fansShown.Remove(gpuFan);
                gpuFan.speed = gpuVoltage = double.NaN;
                gpuGHz = double.NaN;
                temp = power = "";
                vramMax = 0;
                graphics[59] = -1;
            }

            if (inMenu && controls != null)
                GpuHeader();
            if (changed)
                InvalidateVisual();
        }

        void Video(DateTime utc, SensorSnapshot snapshot)
        {
            graphics[59] = -1;
            gpuGHz = double.NaN;
            temp = power = "";
            var details = current == null || current.asleep ? null : current.details;
            if (details != null)
            {
                gpuGHz = details.Clock.At(utc).Value;
                if (details.Temperature.At(utc).Valid) temp = Math.Round(details.Temperature.Value) + "°C";
                if (details.Power.At(utc).Valid) power = Math.Round(details.Power.Value) + " W";
            }
            UpdateFans(snapshot, utc, details);
            gpuVoltage = snapshot == null || current == null || current.power != 1 ? double.NaN :
                BoardSlots.Voltage(snapshot, Metric.GpuVoltage, current.VoltageKey, utc);
            vramMax = 0;
            vram = 0;
            var f = current;
            if (f == null || f.asleep)
                return;
            if (f.Usage.At(utc).Valid) graphics[59] = f.Usage.Value;
            if (f.Used.At(utc).Valid && f.Limit.At(utc).Valid && f.Limit.Value > 0)
            {
                vram = f.Used.Value;
                vramMax = f.Limit.Value;
            }
        }
    }
}
