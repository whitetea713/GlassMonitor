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
        class Frame
        {
            public Adapter card;
            public int power;
            public GpuDetails details;
            public Reading Usage, Used, Limit;
            public bool unified;
            public bool asleep
            {
                get
                {
                    return power > 1;
                }
            }

            public string Mode
            {
                get
                {
                    return !card.Known ? "GPU" : card.Integrated ? "核显" : "独显";
                }
            }
        }

        class Passive : ICollector<Frame[]>
        {
            IntPtr q, engine, dedicated, shared;
            Adapter[] cards = new Adapter[0];
            volatile int scan;
            public void Reset()
            {
                scan = 0;
            }

            public void Close()
            {
                if (q != IntPtr.Zero)
                    PdhCloseQuery(q);
                q = engine = dedicated = shared = IntPtr.Zero;
            }

            void Open()
            {
                if (q != IntPtr.Zero)
                    return;
                if (PdhOpenQueryW(null, IntPtr.Zero, out q) != 0)
                {
                    q = IntPtr.Zero;
                    return;
                }

                PdhAddEnglishCounterW(q, @"\GPU Engine(*)\Utilization Percentage", IntPtr.Zero, out engine);
                PdhAddEnglishCounterW(q, @"\GPU Adapter Memory(*)\Dedicated Usage", IntPtr.Zero, out dedicated);
                PdhAddEnglishCounterW(q, @"\GPU Adapter Memory(*)\Shared Usage", IntPtr.Zero, out shared);
            }

            void Values(IntPtr counter, Action<string, double> consume)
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
                        if (Marshal.ReadInt32(p, 8) > 1)
                            continue;
                        double value = BitConverter.Int64BitsToDouble(Marshal.ReadInt64(p, 16));
                        if (value >= 0)
                            consume(Marshal.PtrToStringUni(Marshal.ReadIntPtr(p)), value);
                    }
                }
                finally
                {
                    Marshal.FreeHGlobal(buffer);
                }
            }

            public Frame[] Collect(DateTime utc)
            {
                if (scan-- <= 0)
                {
                    scan = 29;
                    cards = Adapter.All();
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

                Open();
                if (q == IntPtr.Zero || PdhCollectQueryData(q) != 0)
                {
                    Close();
                    return frames;
                }

                var totals = new System.Collections.Generic.Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
                Values(engine, delegate (string name, double n)
                {
                    int i = name.IndexOf("luid_", StringComparison.OrdinalIgnoreCase);
                    if (i < 0)
                        return;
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
                    Values(f.unified ? shared : dedicated, delegate (string name, double n)
                    {
                        if (name.Equals(f.card.Counter, StringComparison.OrdinalIgnoreCase))
                            f.Used = new Reading(n / 1073741824.0, Unit.GiB, Source.Pdh, utc);
                    });
                }

                return frames;
            }
        }

        readonly Passive passive = new Passive();
        readonly Nvml nvml = new Nvml();
        int missingFanTicks;
        Frame[] devices = new Frame[0];
        Frame current;
        string chosen = "", candidate = "";
        int streak;
        bool pending;
        DateTime lastGpu = DateTime.MinValue;
        void PollAdapters()
        {
            if (pending)
                return;
            pending = true;
            // Capture the UI selection. A late result stays on its own adapter frame.
            string selected = current == null ? chosen : current.card.Id;
            ThreadPool.QueueUserWorkItem(delegate
            {
                Frame[] next = null;
                try
                {
                    next = passive.Collect(DateTime.UtcNow);
                    var target = Array.Find(next, x => x.card.Id == selected);
                    int nvidiaCount = 0;
                    foreach (var device in next)
                        if (device.card.Vendor == 1) nvidiaCount++;
                    if (target == null) nvml.Dispose();
                    else target.details = nvml.Read(target.card, target.power, nvidiaCount);
                }
                catch
                {
                    passive.Close();
                    nvml.Dispose();
                }

                if (Dispatcher.HasShutdownStarted)
                {
                    nvml.Dispose();
                    passive.Close();
                    return;
                }

                Dispatcher.BeginInvoke(new Action(delegate
                {
                    pending = false;
                    if (next != null && (next.Length > 0 || devices.Length == 0 || DateTime.UtcNow - lastGpu > TimeSpan.FromSeconds(35)))
                    {
                        devices = next;
                        if (next.Length > 0)
                            lastGpu = DateTime.UtcNow;
                        SelectCard(false);
                    }
                }));
            });
        }

        static int Rank(Frame f)
        {
            if (f.asleep)
                return 0;
            int score = f.power == 1 ? 10 : 1;
            if (f.Usage.Valid && f.Usage.Value >= 2)
                score += f.card.Integrated ? 3 : 6;
            else if (f.card.Integrated)
                score += 1;
            return score;
        }

        void SelectCard(bool manual)
        {
            Frame best = null, old = null;
            foreach (var f in devices)
            {
                if (current != null && current.card.Id == f.card.Id)
                    old = f;
                if (best == null || Rank(f) > Rank(best))
                    best = f;
            }

            var pick = Array.Find(devices, delegate (Frame f)
            {
                return f.card.Id == chosen;
            });
            if (pick != null)
                best = pick;
            if (old != null && best != old && !manual && pick == null && !old.asleep)
            {
                if (candidate != best.card.Id)
                {
                    candidate = best.card.Id;
                    streak = 0;
                }

                if (++streak < 4)
                    best = old;
                else
                    streak = 0;
            }
            else
                streak = 0;
            bool changed = (current == null ? "" : current.card.Id) != (best == null ? "" : best.card.Id);
            current = best;
            if (changed)
            {
                fansShown.Clear();
                missingFanTicks = 0;
                for (int i = 0; i < 60; i++)
                    graphics[i] = -1;
                gpuGHz = double.NaN;
                temp = power = "";
                vramMax = 0;
            }

            if (current != null && current.asleep)
            {
                if (fansShown.Count > 0) fansShown[0].speed = double.NaN;
                gpuGHz = double.NaN;
                temp = power = "";
                vramMax = 0;
                graphics[59] = -1;
            }

            if (inMenu && controls != null && current != null && Option(4).IsVisible)
                GpuHeader();
            if (changed)
                InvalidateVisual();
        }

        void Video(DateTime utc)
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
            if (details != null && details.Fan.At(utc).Valid)
            {
                if (fansShown.Count == 0) fansShown.Add(new Fan { name = "GPU" });
                fansShown[0].speed = details.Fan.Value;
                missingFanTicks = 0;
            }
            else if (fansShown.Count > 0)
            {
                fansShown[0].speed = double.NaN;
                if (++missingFanTicks >= 25) fansShown.Clear();
            }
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
