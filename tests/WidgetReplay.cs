using System;
using System.Linq;
#if WPF_REPLAY
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
#endif

namespace GlassMonitor
{
    // Built twice. The first executable has no WPF references. The second uses
    // the production renderer with a test-only constructor and no live sources.
    internal static class WidgetReplay
    {
        static readonly DateTime Start = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        internal static void Check(bool ok, string message)
        {
            if (!ok) throw new Exception(message);
        }

        internal static MonitorSnapshot Sample(int tick, string id = "a", int power = 1)
        {
            var now = Start.AddSeconds(tick);
            var cores = new Reading[18];
            for (int i = 0; i < cores.Length; i++)
                cores[i] = new Reading((tick * 43 + i) % 100 + .25, Unit.Percent, Source.Pdh, now);
            var system = new SystemSample(new Reading(tick + .125, Unit.Percent, Source.Windows, now),
                new Reading(4.175, Unit.GHz, Source.Pdh, now), new Reading(10, Unit.GiB, Source.Windows, now),
                new Reading(32, Unit.GiB, Source.Windows, now), cores);
            var gpu = new GpuFrame {
                card = new Adapter { Name = "GPU " + id, Id = id, Counter = id }, power = power, unified = false, VoltageKey = 256,
                Usage = new Reading(98 - tick, Unit.Percent, Source.Pdh, now),
                Used = new Reading(5, Unit.GiB, Source.Pdh, now), Limit = new Reading(8, Unit.GiB, Source.DxCore, now),
                details = power == 1 ? new GpuDetails(now, 2.65, 66.5, 115.5, 1200) : null
            };
            var sensors = new SensorSnapshot(LinkState.Ready, new[] {
                CpuSource.Known[0].Sample(62.75, true, now), CpuSource.Known[1].Sample(45.25, true, now),
                new SensorEntry(Metric.CpuVoltage, BoardSlots.Vcore, new Reading(1.23, Unit.Volts, Source.SensorHost, now)),
                new SensorEntry(Metric.GpuVoltage, 256, new Reading(.89, Unit.Volts, Source.SensorHost, now)),
                new SensorEntry(Metric.FanSpeed, 101, new Reading(0, Unit.Rpm, Source.SensorHost, now))
            });
            return new MonitorSnapshot(system, gpu, sensors, now);
        }

        [STAThread]
        static int Main()
        {
            try { Replay(); return 0; }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex.GetType().Name + " " + ex.Message);
                return 1;
            }
        }

        static void Replay()
        {
            CheckSystemFans();
            CheckDesktopOverlap();
            var display = new WidgetState();
            for (int i = 0; i < 65; i++) display.Apply(Sample(i));
            Check(display.Samples == 60 && display.Cpu[0] == 5.125 && display.Cpu[59] == 64.125 &&
                display.Graphics[0] == 93 && display.Graphics[59] == 34, "raw history rollover");
            var s = Sample(64);
            var history = display.History(s.Utc).ToArray();
            Check(history.Length == 60 && history[0].Load == 5.125 && history[59].CpuC == 62.75 &&
                history[59].SensorUtc == s.Utc && history[59].NvmlUtc == s.Utc &&
                display.History(s.Utc.AddSeconds(60)).Count() == 0, "diagnostic ring age and sample times");
            var sleepy = new WidgetState();
            sleepy.Apply(s);
            sleepy.Apply(Sample(65, "b", 4));
            var last = sleepy.History(s.Utc.AddSeconds(1)).Last();
            Check(double.IsNaN(last.GpuC) && double.IsNaN(last.GpuW) && double.IsNaN(last.NvmlRpm) && last.NvmlUtc == default(DateTime) &&
                sleepy.History(s.Utc.AddSeconds(1)).First().GpuW == 115.5, "no history carry across GPU sleep");
            sleepy.Apply(Sample(2));
            Check(sleepy.History(s.Utc.AddSeconds(-62)).Count() == 1, "UTC clock reset");
            Check(display.CpuTemperature == 62.75 && display.CpuPower == 45.25 && display.CpuVoltage == 1.23 &&
                display.GpuVoltage == .89 && display.GpuTemperature == 66.5, "precision and sources");
            Check(display.Fans.Count == 2 && display.Fans[0].speed == 0, "valid zero RPM");
            var before = display.Cpu.ToArray();
            display.RefreshSensors(s.Gpu, null, s.Utc);
            Check(display.History(s.Utc).Count() == 60 && display.History(s.Utc).Last().CpuC == 62.75,
                "no settings callback in sample history");
            Check(!display.Enhanced && double.IsNaN(display.CpuVoltage) && display.Fans.Single() == display.GpuFan,
                "basic mode preserves GPU fan");
            display.RefreshSensors(s.Gpu, s.Sensors, s.Utc);
            Check(display.Enhanced && display.Fans.Count == 2 && display.CpuTemperature == 62.75 &&
                display.Graphics[0] == 93, "immediate enhanced refresh");
            Check(!display.SelectGpu(Sample(65).Gpu, s.Utc) && display.Graphics[59] == 34, "same GPU between ticks");
            Check(display.SelectGpu(Sample(64, "b", 4).Gpu, s.Utc) && display.Asleep &&
                display.Graphics.All(n => n == -1) && display.Fans.Count == 1 && display.VramMax == 0,
                "switch GPU without losing board fan");
            Check(before.SequenceEqual(display.Cpu), "no extra history ticks");
            display.Apply(s);
            display.Apply(Sample(65, "a", 4));
            Check(display.Fans.Count == 1 && display.Asleep && display.Graphics[59] == -1, "replay sleep");
            display.Apply(new MonitorSnapshot(s.System, s.Gpu, s.Sensors, s.Utc.AddSeconds(6)));
            Check(double.IsNaN(display.CpuTemperature) && display.Graphics[59] < 0 && display.VramMax == 0 &&
                display.Fans.Count == 1 && double.IsNaN(display.Fans[0].speed), "stale sensors, five-second fan slot");
            display.Apply(new MonitorSnapshot(s.System, s.Gpu, s.Sensors, s.Utc.AddSeconds(7)));
            Check(display.Fans.Count == 0, "expired fan slot");
            var empty = new SystemSample(default(Reading), default(Reading), default(Reading), default(Reading), null);
            display.Apply(new MonitorSnapshot(empty, null, null, s.Utc));
            Check(display.Cpu[59] < 0 && double.IsNaN(display.ProcessorLoad(0)) && !display.HasGpu &&
                double.IsNaN(display.Ram) && double.IsNaN(display.CpuGHz), "unavailable data");
            Console.WriteLine("PASS replay, history, sources, GPU switch, sleep and expiry");
#if WPF_REPLAY
            Glass.CheckAnimation();
#endif
        }

        internal static SensorEntry Fan(ushort id, double rpm, DateTime now)
        {
            return new SensorEntry(Metric.FanSpeed, id, new Reading(rpm, Unit.Rpm, Source.SensorHost, now));
        }

        internal static SensorSnapshot Overlap(DateTime utc)
        {
            // Mixed report captured from a desktop. Order and individual speeds
            // carry no information about the wiring of the numbered headers.
            return new SensorSnapshot(LinkState.Ready, new[] {
                Fan(702, 752.92804, utc), Fan(2101, 750, utc), Fan(2401, 0, utc),
                Fan(701, 728.155334, utc), Fan(2301, 724, utc)
            });
        }

        static void CheckDesktopOverlap()
        {
            var state = new WidgetState();
            var gpu = Sample(1).Gpu;
            var t = Sample(1).Utc;
            state.RefreshSensors(null, new SensorSnapshot(LinkState.Ready, new[] {
                Fan(2891, 1700, t), Fan(2871, 2100, t), Fan(2881, 2100, t)
            }), t);
            Check(state.Fans.Select(x => x.name).SequenceEqual(new[] { "CPU", "GPU", "MEM" }),
                "explicit memory tachometer does not collide with GPU");
            state = new WidgetState();
            var both = Overlap(t);
            state.RefreshSensors(gpu, both, t);
            Check(state.Fans.Select(x => x.name).SequenceEqual(new[] { "CPU", "GPU", "CASE" }) &&
                state.Fans[0].speed == 750 && state.Fans[2].speed == 724 &&
                state.DisplayedFanFrame.Entries.Length == 5, "duplicate desktop banks in the live report");
            state.SelectGpu(null, t);
            Check(state.Fans.Count == 2 && state.DisplayedFanFrame == both, "GPU selection cannot revive hidden headers");
            foreach (int seconds in new[] { 1, 5, 6 })
            {
                var next = t.AddSeconds(seconds);
                var numbered = new SensorSnapshot(LinkState.Ready, new[] { Fan(701, 0, next), Fan(702, 800, next) });
                state.RefreshSensors(null, numbered, next);
                Check(state.Fans.Count == 2 && (seconds < 6 ?
                    state.Fans.All(f => double.IsNaN(f.speed)) && state.Fans[0].name == "CPU" :
                    state.Fans[0].name == "FAN1" && state.Fans[0].speed == 0 && state.Fans[1].speed == 800),
                    "named source TTL and numbered fallback " + seconds);
            }
            t = t.AddSeconds(7);
            state.RefreshSensors(null, Overlap(t), t);
            Check(state.Fans.Count == 2 && state.Fans[0].name == "CPU", "named source returns immediately");
            state.RefreshSensors(null, null, t);
            Check(!state.Enhanced && state.Fans.Count == 0, "clear desktop bank selection");
            foreach (var ids in new ushort[][] {
                new ushort[]{ 701,702 }, new ushort[]{ 101,301,701,702 }, new ushort[]{ 2101,701,702 },
                new ushort[]{ 2101,2301,701,702,703 }, new ushort[]{ 2101,2301,2701,2702 },
                new ushort[]{ 2101,2401,701,702 }, new ushort[]{ 2801,2821,701,702 }
            })
            {
                state = new WidgetState();
                state.RefreshSensors(null, new SensorSnapshot(LinkState.Ready,
                    ids.Select(id => Fan(id, 795, t)).ToArray()), t);
                Check(state.Fans.Count == ids.Length, "independent or incomplete banks at identical RPM");
            }
            Console.WriteLine("PASS desktop fan source priority, TTL, fallback and equal-speed channels");
        }

        static void CheckSystemFans()
        {
            foreach (ushort invalid in new ushort[] { 700, 800, 810, 880, 890, 900, 901, 3701 })
                Check(BoardSlots.Header(invalid) == 0, "unassigned fan slot " + invalid);
            Check(BoardSlots.Header(899) == 899 && BoardSlots.Label(899) == "MEM9", "last memory header");
            Check(BoardSlots.Label(701) == "FAN1" && BoardSlots.Label(799) == "FAN99" &&
                BoardSlots.Label(831) == "SYS" && BoardSlots.Label(841) == "PSU" &&
                BoardSlots.Label(851) == "SSD" && BoardSlots.Label(862) == "AUX2" &&
                BoardSlots.Label(871) == "GPU" && BoardSlots.Label(881) == "CPU", "stable fan labels");

            var display = new WidgetState();
            var input = Sample(1);
            var now = input.Utc;
            var game = input.Gpu;
            var supply = new GpuAccess.Profile(2, 1, 1, 0);
            var prior = Sample(0).Gpu;
            foreach (var gpu in new[] { prior, game })
            {
                gpu.card.Known = gpu.ExternalWork = true;
                gpu.card.Node = 7;
                gpu.card.Vendor = 1;
                gpu.Observe(gpu == game ? prior : null, supply, 1);
            }
            var chassis = new SensorSnapshot(LinkState.Ready, new[] {
                Fan(2821, 0, now), Fan(2401, 0, now), Fan(2811, 1200, now), Fan(2801, 1200, now)
            });
            display.RefreshSensors(game, chassis, now);
            Check(game.MobileConfirmed && display.HidingNvmlFan &&
                display.Fans.Select(f => f.name).SequenceEqual(new[] { "LEFT", "MID", "RIGHT" }) &&
                display.Fans[2].speed == 0, "keep equal RPM channels and stopped fan, hide unused pump and overlapping driver group");
            display.SelectGpu(Sample(2, "b", 4).Gpu, now.AddSeconds(1));
            Check(display.Asleep && display.Fans.Count == 3 && display.DisplayedFanFrame == chassis,
                "GPU sleep or switch must not clear chassis channels");
            var partial = new SensorSnapshot(LinkState.Ready, new[] { Fan(2821, 900, now.AddSeconds(2)) });
            display.RefreshSensors(null, partial, now.AddSeconds(2));
            Check(display.Fans.Count == 3 && double.IsNaN(display.Fans[0].speed) &&
                display.Fans[2].speed == 900, "temporary fan loss preserves its slot but drops the number");
            display.RefreshSensors(null, partial, now.AddSeconds(6));
            Check(display.Fans.Single().name == "RIGHT", "expired positions do not relabel remaining fans");

            display = new WidgetState();
            var desktop = Sample(1).Gpu;
            display.RefreshSensors(desktop, new SensorSnapshot(LinkState.Ready, new[] { Fan(702, 1200, now) }), now);
            Check(display.Fans.Count == 2 && display.Fans.Contains(display.GpuFan) && display.Fans[1].name == "FAN2",
                "unrelated desktop fan does not mask NVML");
            display = new WidgetState();
            display.RefreshSensors(desktop, new SensorSnapshot(LinkState.Ready, new[] { Fan(2871, 975, now) }), now);
            Check(display.Fans.Single().speed == 975 && display.HidingNvmlFan, "prefer explicit GPU fan over driver group");

            display = new WidgetState();
            display.RefreshSensors(null, new SensorSnapshot(LinkState.Ready, new[] {
                Fan(702, 500, now), Fan(2831, 1000, now), Fan(2871, 1400, now), Fan(2881, 900, now) }), now);
            Check(display.Fans.Select(f => f.name).SequenceEqual(new[] { "CPU", "GPU", "SYS", "FAN2" }),
                "compact roles precede numbered channels");

            var code = CpuSource.IntelCode.Sample(1.229, true, now);
            var referenceFrame = new SensorSnapshot(LinkState.Ready, new[] { code });
            display.RefreshSensors(null, referenceFrame, now);
            Check(display.CpuVoltageReference && display.CpuVoltage == 1.229, "code shown only as reference");
            display.RefreshSensors(null, referenceFrame, now.AddSeconds(6));
            Check(!display.CpuVoltageReference && double.IsNaN(display.CpuVoltage), "reference expires");
            display.RefreshSensors(null, referenceFrame, now);
            display.RefreshSensors(null, null, now);
            Check(!display.CpuVoltageReference && double.IsNaN(display.CpuVoltage), "reference cleared in basic mode");
            var measured = new SensorEntry(Metric.CpuVoltage, 7, new Reading(1.08, Unit.Volts, Source.SensorHost, now));
            display.RefreshSensors(null, new SensorSnapshot(LinkState.Ready, new[] { code, measured }), now);
            Check(!display.CpuVoltageReference && display.CpuVoltage == 1.08, "board beats redundant reference");
            display.RefreshSensors(null, referenceFrame, now);
            foreach (ushort id in new ushort[] { 6, 7, 8, 9, 10, 11, 12 })
            {
                var voltage = new SensorEntry(Metric.CpuVoltage, id, new Reading(1.021, Unit.Volts, Source.SensorHost, now));
                display.RefreshSensors(null, new SensorSnapshot(LinkState.Ready, new[] { voltage }), now);
                Check(display.CpuVoltage == 1.021 && !display.CpuVoltageReference, "accepted CPU voltage source " + id);
            }
            Console.WriteLine("PASS chassis labels, zero RPM, adapter independence, fan loss, NVML overlap and Vcore sources");
        }
    }

#if WPF_REPLAY
    internal partial class Glass
    {
        Glass(ProcessorInfo[] topology)
        {
            Width = 254;
            Height = 180;
            PrepareBars(topology, false);
            BindBars();
            targetBar = bars[0];
        }

        static System.Collections.Generic.IEnumerable<Drawing> Parts(DrawingGroup group)
        {
            foreach (Drawing d in group.Children)
            {
                yield return d;
                var child = d as DrawingGroup;
                if (child != null) foreach (var item in Parts(child)) yield return item;
            }
        }

        static DrawingGroup RenderTrace(HistoryTrace trace)
        {
            var group = new DrawingGroup();
            using (var dc = group.Open()) trace.Draw(dc, Brushes.Gray, new Pen(Brushes.Blue, 1.4), Brushes.Blue, 26);
            return group;
        }

        static EllipseGeometry Marker(DrawingGroup group)
        {
            return Parts(group).OfType<GeometryDrawing>().Select(d => d.Geometry).OfType<EllipseGeometry>().SingleOrDefault();
        }

        static void CheckTrace()
        {
            var trace = new HistoryTrace();
            var bar = new CoreBar(new ProcessorInfo(), 0, false) {
                box = new Rect(0, 0, 10, barH), fill = new RectangleGeometry() };
            var data = Enumerable.Range(0, 60).Select(i => (double)i).ToArray();
            var series = Array.AsReadOnly(data);
            data[59] = 0;
            trace.Update(series, 1, 0, true, true);
            bar.SetTarget(0, 0, true);
            WidgetReplay.Check(Marker(RenderTrace(trace)).Center.Y == 0 && !trace.Advance(.5), "first sample should snap");
            data[58] = 0;
            data[59] = 100;
            trace.Update(series, 60, 1, true, true);
            bar.SetTarget(100, 1, true);
            var view = RenderTrace(trace);
            var dot = Marker(view);
            var slide = Parts(view).OfType<DrawingGroup>().Select(g => g.Transform).OfType<TranslateTransform>().Single(t => t.Y == 0);
            var body = Parts(view).OfType<GeometryDrawing>().Select(d => d.Geometry).OfType<StreamGeometry>().Single(p => p.IsFrozen);
            double step = 164.0 / 44;
            WidgetReplay.Check(Math.Abs(slide.X - step) < .0001 && Math.Abs(body.Bounds.Left + step) < .0001 &&
                Math.Abs(body.Bounds.Right + step - 164) < .0001 && dot.Center.X == 164, "45-point clip and guard sample");
            foreach (double dt in new[] { .035, .16, .2, .38, .5, .97, 1.0 })
            {
                if (dt == .2) trace.Update(series, 60, 1 + dt, true, false);
                trace.Advance(1 + dt);
                bar.Advance(1 + dt);
                WidgetReplay.Check(Math.Abs(slide.X - (1 - dt) * step) < .00001 &&
                    Math.Abs(-dot.Center.Y / 19 - bar.fill.Rect.Height / barH) < .00001, "shared progress and linear slide");
                if (dt == .38) WidgetReplay.Check(Math.Abs(dot.Center.Y + 17.1) < .00001, "380 ms rise to 90%");
            }
            data[58] = 100;
            data[59] = 0;
            trace.Update(series, 60, 2, true, true);
            bar.SetTarget(0, 2, true);
            trace.Advance(2.48);
            bar.Advance(2.48);
            WidgetReplay.Check(Math.Abs(dot.Center.Y + 1.9) < .00001 &&
                Math.Abs(bar.fill.Rect.Height - 1.8) < .00001, "480 ms fall to 10%");
            data[58] = 0;
            data[59] = 90;
            trace.Update(series, 60, 2.48, true, true);
            bar.SetTarget(90, 2.48, true);
            trace.Advance(2.49);
            bar.Advance(2.49);
            WidgetReplay.Check(dot.Center.Y < -1.9 && Math.Abs(-dot.Center.Y / 19 - bar.fill.Rect.Height / barH) < .00001,
                "no wrong-way carry on reversal");
            WidgetReplay.Check(!trace.Advance(10) && !bar.Advance(10) && Math.Abs(dot.Center.Y + 17.1) < .00001,
                "settled after stall");
            data[59] = -1;
            trace.Update(series, 60, 11, true, true);
            WidgetReplay.Check(Marker(RenderTrace(trace)) == null, "no marker when unavailable");
            data[58] = -1;
            data[59] = 50;
            trace.Update(series, 60, 12, true, true);
            var restored = RenderTrace(trace);
            WidgetReplay.Check(Marker(restored).Center.Y == -9.5 &&
                !Parts(restored).OfType<GeometryDrawing>().Any(d => d.Geometry is StreamGeometry && !d.Geometry.IsFrozen), "no bridge over missing sample");
            for (int i = 0; i < data.Length; i++) data[i] = 50;
            WidgetReplay.Check(!trace.Update(series, 60, 13, true, true), "flat window should idle");
            Console.WriteLine("PASS 45 visible, scroll, CPU/bar sync, reversal, gaps and idle");
        }

        static void CheckMenuCurves(Glass widget)
        {
            WidgetReplay.Check(MenuSize(0) == .92 && MenuSize(1) == 1 && MenuAlpha(0) == 0 &&
                MenuAlpha(.84) == 1 && Math.Abs(MenuAlpha(.42) - .5) < .000001, "menu B bounds");
            widget.menuStart = 0;
            widget.menuFrom = 0;
            widget.revealing = true;
            WidgetReplay.Check(widget.MenuProgress(.1) == .5 && widget.MenuProgress(.2) == 1, "200 ms open");
            widget.menuFrom = widget.MenuProgress(.1);
            widget.menuStart = .1;
            widget.revealing = false;
            WidgetReplay.Check(Math.Abs(widget.MenuProgress(.14) - .25) < .000001 &&
                widget.MenuProgress(.181) == 0, "reverse without restarting a 160 ms close");
            widget.menuFrom = 0;
            var right = MenuPivot(206, 280, 6, 4);
            var left = MenuPivot(206, 280, 200, 4);
            var below = MenuPivot(206, 280, 103, 4);
            var above = MenuPivot(206, 280, 103, 275);
            WidgetReplay.Check(Math.Abs(right.X - 18.4) < .000001 && right.Y == left.Y && right.X + left.X == 206 &&
                above.X == below.X && Math.Abs(above.Y + below.Y - 276) < .000001, "mirrored menu pivots");
            Console.WriteLine("PASS menu B progress, opacity, reversal and pivots");
        }

        static void CheckMotion()
        {
            CheckTrace();

            var ring = new Ring();
            WidgetReplay.Check(!ring.SetTarget(10, 100, 0, true) && ring.Progress == .1, "first sample");
            WidgetReplay.Check(!ring.SetTarget(10.5, 100, 0, true) && ring.Progress == .105, "small change");
            ring.SetTarget(100, 100, 0, true);
            ring.Advance(.175);
            WidgetReplay.Check(Math.Abs(ring.Progress - .5525) < .00001 &&
                ((ArcSegment)ring.Path.Figures[0].Segments[0]).IsLargeArc, "ring crosses half");
            WidgetReplay.Check(!ring.Advance(.35) && ring.Progress == 1, "350 ms rise");
            ring.SetTarget(90, 100, 1, true);
            WidgetReplay.Check(ring.Advance(1.44) && !ring.Advance(1.46), "450 ms release");
            ring.SetTarget(0, 100, 2, true);
            WidgetReplay.Check(ring.Advance(2.69) && !ring.Advance(2.71) && ring.Progress == 0, "700 ms drop");
            ring.SetTarget(90, 100, 3, true);
            WidgetReplay.Check(!ring.SetTarget(5, 20, 3.1, true) && ring.Progress == .25, "capacity reset");
            WidgetReplay.Check(!ring.SetTarget(0, 0, 4, true) && ring.Progress == 0, "missing ring");
            Console.WriteLine("PASS ring timing");
        }

        static void CheckLaptop(ProcessorInfo[] topology)
        {
            const string counter = "luid_0x00000000_0x12345678_phys_0";
            string engine = "pid_123_" + counter + "_eng_0_engtype_3D";
            int luid = engine.IndexOf("luid_", StringComparison.Ordinal);
            WidgetReplay.Check(Passive.ExternalEngine(engine, luid, counter, "pid_12_") &&
                !Passive.ExternalEngine(engine, luid, counter, "pid_123_") &&
                !Passive.ExternalEngine(engine, luid, counter + "0", "pid_12_") &&
                !Passive.ExternalEngine(engine, luid, "luid_0x00000000", "pid_12_"), "PDH process and adapter scope");

            var view = new Glass(topology) { chosen = "d", profile = new GpuAccess.Profile(2, 1, 1, 0) };
            view.BuildMenu();
            object header = null;
            for (int i = 0; i < 24; i++)
            {
                bool game = i >= 10 && i < 18;
                var input = WidgetReplay.Sample(i, "d", game || (i < 10 && i % 2 == 0) ? 1 : 4);
                var gpu = input.Gpu;
                gpu.card.Known = true;
                gpu.card.Node = 7;
                gpu.card.Vendor = 1;
                gpu.VoltageKey = -1;
                gpu.ExternalWork = game;
                if (!game) gpu.Usage = new Reading(double.NaN, Unit.Percent, Source.Pdh, input.Utc);
                gpu.Observe(view.current, view.profile, 1);
                if (!gpu.MobileConfirmed) gpu.details = null;
                view.devices = new[] { gpu };
                view.SelectCard(false);
                view.GpuHeader();
                view.ApplySnapshot(new MonitorSnapshot(input.System, gpu, null, input.Utc), false);
                var expected = i >= 22 ? GpuActivity.Sleeping :
                    game && i >= 11 ? GpuActivity.Active : GpuActivity.Standby;
                WidgetReplay.Check(view.state.Activity == expected && view.state.Asleep == gpu.asleep &&
                    view.state.Samples == i + 1 && view.state.GpuName == "GPU d", "mobile display " + i);
                var row = (System.Windows.Controls.StackPanel)view.Option(4).Header;
                var option = (System.Windows.Controls.Button)view.gpuChoices.Children[2];
                var sub = (System.Windows.Controls.StackPanel)option.Content;
                WidgetReplay.Check(((System.Windows.Controls.TextBlock)row.Children[0]).Text.EndsWith(ActivityText(expected)) &&
                    ((System.Windows.Controls.TextBlock)sub.Children[1]).Text.EndsWith(ActivityText(expected)), "mobile menu " + i);
                if (i == 0) header = row;
                if (i < 10) WidgetReplay.Check(header == row, "raw power rebuilt standby header");
                if (i == 9 || i == 23) WidgetReplay.Check(view.videoHeight == 27, "compact standby/sleep");
                if (i == 11 || i == 16) WidgetReplay.Check(view.videoHeight == 54 && view.state.GpuTemperature == 66.5 &&
                    view.state.GpuPower == 115.5 && double.IsNaN(view.state.GpuVoltage), "measured game values");
                if (gpu.asleep) WidgetReplay.Check(view.state.Graphics[59] < 0 && view.state.VramMax == 0 &&
                    double.IsNaN(view.state.GpuTemperature) && !view.state.Fans.Contains(view.state.GpuFan),
                    "no stale measurements during debounce");
                var visual = new DrawingVisual();
                using (var dc = visual.RenderOpen()) view.OnRender(dc);
            }
            Console.WriteLine("PASS mobile WPF standby, submenu, game, sleep and immediate invalidation");
        }

        static void CheckFanRow(ProcessorInfo[] topology)
        {
            var view = new Glass(topology);
            var sample = WidgetReplay.Sample(1);
            var board = new SensorSnapshot(LinkState.Ready, new[] {
                WidgetReplay.Fan(2829, 12000, sample.Utc), WidgetReplay.Fan(2831, 0, sample.Utc),
                WidgetReplay.Fan(2871, 2300, sample.Utc)
            });
            for (int i = 0; i < 6; i++)
                view.ApplySnapshot(new MonitorSnapshot(sample.System, sample.Gpu, board, sample.Utc), false);
            WidgetReplay.Check(view.fanRows == 1 && view.Height == 212 && view.state.Fans.Count == 3,
                "three chassis fans keep the standard single row");
            var group = new DrawingGroup();
            using (view.d = group.Open()) view.Fans();
            view.d = null;
            var labels = Parts(group).OfType<GlyphRunDrawing>().Select(x => x.Bounds).OrderBy(x => x.Left).ToArray();
            WidgetReplay.Check(labels.Length >= 7 && labels.Last().Right < view.Width, "WPF fan row has heading and three pairs");
            for (int i = 1; i < labels.Length; i++)
                WidgetReplay.Check(labels[i].Left >= labels[i - 1].Right, "overlapping RPM text at " + i);
            Console.WriteLine("PASS WPF compact fan labels and RPM spacing");
            view = new Glass(topology);
            board = WidgetReplay.Overlap(sample.Utc);
            for (int i = 0; i < 6; i++)
                view.ApplySnapshot(new MonitorSnapshot(sample.System, sample.Gpu, board, sample.Utc), false);
            WidgetReplay.Check(view.fanRows == 1 && view.Height == 212 && view.state.Fans.Count == 3,
                "overlap must not add a second row");
            var report = new System.Text.StringBuilder();
            view.DescribeFanDisplay(report);
            WidgetReplay.Check(report.ToString().Contains("FAN1") && report.ToString().Contains("FAN2") &&
                report.ToString().Contains("hidden: named desktop headers"), "show suppression reason in diagnostics");
            report.Clear();
            view.AppendHistory(report, sample.Utc);
            WidgetReplay.Check(report.ToString().Contains("1200 FAN2@702=752.928") &&
                report.ToString().Contains("CPU@2101=750,AIO@2401=0,FAN1@701=728.1553,CASE@2301=724"),
                "unfiltered fan history includes real zeros and NVML estimate separately");
            view.ApplySnapshot(new MonitorSnapshot(sample.System, sample.Gpu, board, sample.Utc.AddSeconds(7)), false);
            report.Clear();
            view.AppendHistory(report, sample.Utc.AddSeconds(7));
            WidgetReplay.Check(report.ToString().TrimEnd().EndsWith("N/A -"), "no stale historical RPM");
            Console.WriteLine("PASS desktop single row and overlap diagnostic");
        }

        static MonitorSnapshot CoreSample(int tick, double a, double b)
        {
            var sample = WidgetReplay.Sample(tick);
            var values = new[] { a, b, 15, 27 }.Select(x => new Reading(x, Unit.Percent, Source.Pdh, sample.Utc)).ToArray();
            var s = sample.System;
            return new MonitorSnapshot(new SystemSample(s.Cpu, s.Clock, s.MemoryUsed, s.MemoryTotal, values),
                sample.Gpu, sample.Sensors, sample.Utc);
        }

        static void CheckCoreBars()
        {
            var sets = new System.Collections.Generic.Dictionary<int, int> { { 0, 3 }, { 1, 3 }, { 64, 3 } };
            var masks = new System.Collections.Generic.Dictionary<int, int> { { 0, 5 }, { 1, 5 }, { 64, 6 } };
            WidgetReplay.Check(CpuTopology.SameCores(sets, masks), "different group-local numbering");
            masks[1] = 7;
            WidgetReplay.Check(!CpuTopology.SameCores(sets, masks) && !CpuTopology.SameCores(masks, sets),
                "contradictory sibling sets cannot be merged");
            var topology = new[] {
                new ProcessorInfo { core = 3, lp = 7, level = 1 }, new ProcessorInfo { core = 3, lp = 6, level = 1 },
                new ProcessorInfo { core = 4, lp = 11, level = 1 }, new ProcessorInfo { core = 5, lp = 12, level = 0 }
            };
            CpuTopology.Arrange(topology, true);
            var view = new Glass(topology);
            var pair = view.bars[0];
            WidgetReplay.Check(view.logicalCount == 4, "diagnostic thread count must not follow cells");
            var single = view.bars[1];
            view.ApplySnapshot(CoreSample(1, 95, 44), false);
            var hi = pair.fill.Rect;
            var lo = pair.overlap.Rect;
            WidgetReplay.Check(view.bars.Length == 3 && Math.Abs(hi.Height - .95 * barH) < .00001 &&
                Math.Abs(lo.Height - .44 * barH) < .00001 && Math.Abs(hi.Bottom - pair.box.Bottom) < .00001 &&
                Math.Abs(lo.Bottom - pair.box.Bottom) < .00001,
                "SMT layers must share a baseline and retain max/min");
            foreach (double tint in new[] { 0.0, 1.0 })
            {
                view.SetValue(TintProperty, tint);
                var drawing = new DrawingGroup();
                using (view.d = drawing.Open()) view.Activity();
                view.d = null;
                Func<Geometry, Color> color = g => ((SolidColorBrush)Parts(drawing).OfType<GeometryDrawing>()
                    .Single(x => x.Geometry == g).Brush).Color;
                WidgetReplay.Check(color(pair.fill) == view.C(tint == 0 ? "9DAAB8" : "649AB9") &&
                    color(pair.overlap) == view.C(tint == 0 ? "F7FBFF" : "A2E5FF") &&
                    color(single.fill) == color(pair.overlap), "SMT and single-thread contrast");
            }
            view.ApplySnapshot(CoreSample(2, 44, 95), true);
            WidgetReplay.Check(!pair.Advance(MotionTime + .1) && hi == pair.fill.Rect && lo == pair.overlap.Rect &&
                view.tipLoad.Text == "44.0%" && view.tipLoadSecond.Text == "95.0%", "swap updates only logical values");
            view.UpdateMotion(false);
            pair.SetTarget(100, 24, 0, true);
            pair.Advance(.38);
            WidgetReplay.Check(Math.Abs(pair.fill.Rect.Height / barH - .995) < .00001, "SMT max rise at 380 ms");
            pair.Advance(.48);
            WidgetReplay.Check(Math.Abs(pair.overlap.Rect.Height / barH - .26) < .00001, "SMT min fall at 480 ms");
            string preference = UiLanguage.Preference;
            foreach (string language in new[] { UiLanguage.Chinese, UiLanguage.English })
            {
                UiLanguage.Select(language);
                view.BarText();
                string lp = UiLanguage.Text("逻辑处理器 ", "Logical processor ");
                WidgetReplay.Check(view.tipLine.Text.StartsWith(UiLanguage.Text("物理核心 3", "Physical core 3")) &&
                    view.tipLine.Text.Contains("P-Core") && view.tipDetail.Text == lp + "6" && view.tipSecond.Text == lp + "7",
                    "bilingual SMT tooltip order");
            }
            UiLanguage.Select(preference);
            view.ApplySnapshot(CoreSample(3, double.NaN, 66), false);
            WidgetReplay.Check(pair.HasTarget && !pair.HasOverlap && Math.Abs(pair.fill.Rect.Height - .66 * barH) < .00001 &&
                !view.tipLoad.Text.Contains("%") && view.tipLoadSecond.Text == "66.0%", "missing sibling must not become zero");
            view.ApplySnapshot(CoreSample(4, double.NaN, double.NaN), false);
            WidgetReplay.Check(!pair.HasTarget && !pair.HasOverlap, "missing pair must hide both fills");
            view.HideBar();
            view.LocateBar(new Point(pair.box.Left + 1, rowY + 2));
            WidgetReplay.Check(view.targetBar == pair && view.delay.IsEnabled && view.delay.Interval.TotalMilliseconds == 220,
                "initial tooltip delay");
            view.LocateBar(new Point((pair.box.Right + single.box.Left) / 2, rowY + 2));
            WidgetReplay.Check(view.targetBar != null, "hover gap dropped target");
            view.LocateBar(new Point(single.box.Left + 1, rowY + 2));
            WidgetReplay.Check(view.targetBar == single && view.tipLine.Text.Contains("11") && view.tipLoad.Text == "15.0%",
                "single-thread tooltip uses original sample index");
            view.HideBar();
            view.PrepareBars(new[] {
                new ProcessorInfo { core = 0, lp = 0, level = 0 }, new ProcessorInfo { group = 1, core = 0, lp = 0, level = 0 },
                new ProcessorInfo { lp = 1 }, new ProcessorInfo { lp = 2 },
                new ProcessorInfo { core = 1, lp = 3, level = 0 }, new ProcessorInfo { core = 1, lp = 4, level = 0 },
                new ProcessorInfo { core = 1, lp = 5, level = 0 },
                new ProcessorInfo { core = 2, lp = 6, level = 1 }, new ProcessorInfo { core = 2, lp = 7, level = 0 },
                new ProcessorInfo { core = 3, lp = 8, level = 0 }, new ProcessorInfo { core = 3, lp = 8, level = 0 }
            }, true);
            WidgetReplay.Check(view.bars.Length == 11, "cross-group, unknown, triple, mismatched and duplicate IDs must not merge");
            view.PrepareBars(Enumerable.Range(0, 256).Select(i => new ProcessorInfo {
                group = i / 64, core = i % 64 / 2, lp = i % 64, level = 0 }).ToArray(), true);
            WidgetReplay.Check(view.bars.Length == 128 && view.bars.Select(b => b.box.Top).Distinct().Count() > 1 &&
                view.bars.All(b => b.box.Width > 0 && b.box.Left >= 16 && b.box.Right <= 238.001 &&
                    b.box.Top >= rowY && b.box.Bottom <= rowY + barH + .001), "group-local SMT rows outside strip");
            Console.WriteLine("PASS SMT min/max, exchange, missing values, bilingual hover, mixed topology and 256 threads");
        }

        internal static void CheckAnimation()
        {
            CheckMotion();
            CheckCoreBars();
            var topology = Enumerable.Range(0, 18).Select(i => new ProcessorInfo {
                core = i, lp = i, level = i < 6 ? 1 : 0 }).ToArray();
            CpuTopology.Arrange(topology, true);
            CheckFanRow(topology);
            CheckLaptop(topology);
            var live = new Glass(topology);
            var still = new Glass(topology);
            CheckMenuCurves(still);
            for (int tick = 0; tick < 65; tick++)
            {
                var input = WidgetReplay.Sample(tick);
                live.ApplySnapshot(input, true);
                still.ApplySnapshot(input, false);
                WidgetReplay.Check(live.state.Cpu.SequenceEqual(still.state.Cpu) &&
                    live.state.Graphics.SequenceEqual(still.state.Graphics) && live.state.Samples == still.state.Samples &&
                    live.tipLoad.Text == still.tipLoad.Text &&
                    live.tipLoad.Text == F(input.System.Processor(0).Value, "0.0") + "%",
                    "animations changed readings or tooltip");
            }
            WidgetReplay.Check(live.motionClock != null && live.motionClock.IsEnabled && still.motionClock == null, "one animated and one static view");
            var history = live.state.Cpu.ToArray();
            var tooltip = live.tipLoad.Text;
            live.UpdateMotion(false);
            WidgetReplay.Check(!live.motionClock.IsEnabled &&
                live.bars[0].fill.Rect == still.bars[0].fill.Rect, "stop at latest target");
            foreach (double tint in new[] { 0.0, .5, 1.0 })
            {
                live.SetValue(TintProperty, tint);
                var visual = new DrawingVisual();
                using (var dc = visual.RenderOpen()) live.OnRender(dc);
                var image = new RenderTargetBitmap(254, (int)live.Height, 96, 96, PixelFormats.Pbgra32);
                image.Render(visual);
                WidgetReplay.Check(!visual.ContentBounds.IsEmpty && live.state.Cpu.SequenceEqual(history) &&
                    live.tipLoad.Text == tooltip, "render must not mutate samples");
            }
            Console.WriteLine("PASS offline WPF drawing, animated/static history parity and tooltip");

            // Async adapter changes must clear the old plot between sample ticks.
            still.devices = new[] { WidgetReplay.Sample(64, "a", 4).Gpu };
            still.SelectCard(false);
            WidgetReplay.Check(still.state.Asleep && Marker(RenderTrace(still.gpuTrace)) == null, "same adapter went to sleep");
            var other = WidgetReplay.Sample(65, "b").Gpu;
            other.Usage = new Reading(80, Unit.Percent, Source.Pdh, DateTime.UtcNow);
            still.devices = new[] { other };
            still.SelectCard(true);
            var plot = RenderTrace(still.gpuTrace);
            WidgetReplay.Check(Marker(plot).Center.Y == -15.2 && still.state.Graphics.Take(59).All(x => x < 0) &&
                Parts(plot).OfType<GeometryDrawing>().Count() == 1 && still.state.Cpu.SequenceEqual(history),
                "switch without old trace or extra CPU tick");
            Console.WriteLine("PASS adapter switch and sleep between sample ticks");

            // Dispatch real WPF clock ticks, with no live collector or timer sampling.
            live.ShowInTaskbar = live.ShowActivated = false;
            live.WindowStyle = WindowStyle.None;
            live.AllowsTransparency = true;
            live.Left = live.Top = -30000;
            live.Show();
            int changes = 0;
            live.bars[0].fill.Changed += delegate { changes++; };
            var next = WidgetReplay.Sample(65);
            // Same direction as the CPU step, deliberately different amplitude.
            next = new MonitorSnapshot(new SystemSample(next.System.Cpu, next.System.Clock, next.System.MemoryUsed,
                next.System.MemoryTotal, new[] { new Reading(99, Unit.Percent, Source.Pdh, next.Utc) }),
                next.Gpu, next.Sensors, next.Utc);
            next.Gpu.Used = new Reading(2, Unit.GiB, Source.Pdh, next.Utc);
            live.ApplySnapshot(next, true);
            WidgetReplay.Check(live.state.Vram == 2 && live.videoRing.Progress == 5.0 / 8,
                "VRAM label updates before the animated arc");
            string latest = live.tipLoad.Text;
            int frames = 0;
            var dot = Marker(RenderTrace(live.cpuTrace));
            double from = live.bars[0].fill.Rect.Height;
            double to = next.System.Processor(0).Value * barH / 100;
            live.motionClock.Tick += delegate
            {
                double loadProgress = (-dot.Center.Y * 100 / 19 - 64.125) / (next.System.Cpu.Value - 64.125);
                double barProgress = (live.bars[0].fill.Rect.Height - from) / (to - from);
                WidgetReplay.Check(Math.Abs(loadProgress - barProgress) < .00001, "WPF trace and bar phase diverged");
                frames++;
            };
            var frame = new System.Windows.Threading.DispatcherFrame();
            var time = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2.2) };
            time.Tick += delegate { time.Stop(); frame.Continue = false; };
            time.Start();
            System.Windows.Threading.Dispatcher.PushFrame(frame);
            live.Close();
            WidgetReplay.Check(changes > 3 && !live.motionClock.IsEnabled, "WPF motion did not tick and stop: " + changes +
                " clock " + live.motionClock.IsEnabled);
            WidgetReplay.Check(live.videoRing.Progress == .25 && live.state.Cpu[59] == 65.125 && live.tipLoad.Text == latest &&
                Math.Abs(live.bars[0].fill.Rect.Height - live.state.ProcessorLoad(0) * barH / 100) < .00001,
                "N0 readings and final geometry");
            WidgetReplay.Check(frames > 3, "missing motion frames");
            Console.WriteLine("PASS WPF ticks stopped, synchronized frames: " + frames + ", changes on first bar: " + changes);
            var bar = live.bars[0];
            WidgetReplay.Check(!bar.SetTarget(double.NaN, 0, true) && !bar.HasTarget, "hide missing bar");
            WidgetReplay.Check(!bar.SetTarget(50, 1, true) && bar.fill.Rect.Height == barH / 2,
                "initialize restored bar without a false sweep");
        }
    }
#endif
}
