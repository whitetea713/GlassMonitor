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
        class Passive : ICollector<GpuFrame[]>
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
            static readonly string ownProcess = OwnPrefix();
            static string OwnPrefix()
            {
                using (var process = System.Diagnostics.Process.GetCurrentProcess())
                    return "pid_" + process.Id + "_";
            }
            internal static bool ExternalEngine(string instance, int luid, string counter, string self)
            {
                return luid > 4 && instance.StartsWith("pid_", StringComparison.OrdinalIgnoreCase) &&
                    !instance.StartsWith(self, StringComparison.OrdinalIgnoreCase) &&
                    string.Compare(instance, luid, counter, 0, counter.Length, StringComparison.OrdinalIgnoreCase) == 0 &&
                    string.Compare(instance, luid + counter.Length, "_eng_", 0, 5, StringComparison.OrdinalIgnoreCase) == 0;
            }

            public bool Mobile, Economy;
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

            public GpuFrame[] Collect(DateTime utc)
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

                var frames = new GpuFrame[cards.Length];
                int awake = 0;
                for (int i = 0; i < cards.Length; i++)
                {
                    Adapter c = cards[i];
                    bool uma = c.Integrated || c.Dedicated <= 0;
                    frames[i] = new GpuFrame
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
                    // Reuse this PDH batch. The widget's own WPF rendering must never
                    // qualify a sleeping laptop GPU for a vendor call.
                    if (Mobile && n >= 2)
                        foreach (var f in frames)
                            if (f.power == 1 && f.card.Vendor == 1 && !f.ExternalWork &&
                                ExternalEngine(name, i, f.card.Counter, ownProcess))
                                f.ExternalWork = true;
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

            void ReadMemory(GpuFrame[] frames, bool unified, DateTime utc)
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
        GpuFrame[] devices = new GpuFrame[0];
        GpuFrame current;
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
            var priorDevices = devices;
            var requested = chosen;
            ThreadPool.QueueUserWorkItem(delegate
            {
                GpuFrame[] next = null;
                var supply = new GpuAccess.Profile(0, 255, 255, 1);
                try
                {
                    supply = GpuAccess.Current();
                    passive.Economy = supply.Economy;
                    passive.Mobile = supply.Mobile;
                    bool refresh = passive.RefreshPending;
                    next = passive.Collect(DateTime.UtcNow);
                    var target = Array.Find(next, x => x.card.Id == selected);
                    int nvidiaCount = 0;
                    foreach (var device in next)
                        if (device.card.Vendor == 1) nvidiaCount++;
                    if (supply.Mobile)
                        foreach (var frame in next)
                        {
                            GpuFrame prior = null;
                            if (!refresh)
                                foreach (var old in priorDevices)
                                    if (GpuSelection.Same(old, frame)) { prior = old; break; }
                            frame.Observe(prior, supply, nvidiaCount);
                        }
                    string skip = refresh || passive.RefreshPending ? "adapter refresh" :
                        GpuSelection.NvmlBlock(previous, target, supply, nvidiaCount, DateTime.UtcNow);
                    if (skip != null)
                    {
                        if (target != null) target.NvmlSkip = skip;
                        nvml.Dispose();
                    }
                    else
                    {
                        Func<bool> mobileGuard = null;
                        if (supply.Mobile)
                            mobileGuard = delegate {
                                return Volatile.Read(ref gpuState) == 1 && !passive.RefreshPending &&
                                    Volatile.Read(ref chosen) == requested && target.FreshWork(DateTime.UtcNow);
                            };
                        target.details = nvml.Read(target.card, target.power, nvidiaCount, out target.NvmlSkip, mobileGuard);
                        if (supply.Desktop && enhanced != null && target.card.Known && !target.card.Integrated &&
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
            current = best;
            if (enhanced != null) enhanced.SelectGpu(current == null ? -1 : current.VoltageKey);
            var wasActivity = state.Activity;
            bool wasAsleep = state.Asleep;
            bool changed = state.SelectGpu(current, DateTime.UtcNow);
            if (changed || wasAsleep != state.Asleep || wasActivity != state.Activity)
            {
                double now = MotionTime;
                gpuTrace.Update(state.Graphics, state.Samples, now, false, false);
                videoRing.SetTarget(state.Vram, state.VramMax, now, false);
                InvalidateVisual();
            }
            if (changed)
            {
                showVram = state.HasGpu && !state.Asleep;
                memoryWait = 0;
            }

            if (inMenu && controls != null)
                GpuHeader();
        }
    }
}
