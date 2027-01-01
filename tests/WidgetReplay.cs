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
            var display = new WidgetState();
            for (int i = 0; i < 65; i++) display.Apply(Sample(i));
            Check(display.Samples == 60 && display.Cpu[0] == 5.125 && display.Cpu[59] == 64.125 &&
                display.Graphics[0] == 93 && display.Graphics[59] == 34, "raw history rollover");
            var s = Sample(64);
            Check(display.CpuTemperature == 62.75 && display.CpuPower == 45.25 && display.CpuVoltage == 1.23 &&
                display.GpuVoltage == .89 && display.GpuTemperature == 66.5, "precision and sources");
            Check(display.Fans.Count == 2 && display.Fans[0].speed == 0, "valid zero RPM");
            var before = display.Cpu.ToArray();
            display.RefreshSensors(s.Gpu, null, s.Utc);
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
            var bar = new ThreadBar(new ProcessorInfo(), 0, false) {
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

        internal static void CheckAnimation()
        {
            CheckMotion();
            var topology = Enumerable.Range(0, 18).Select(i => new ProcessorInfo {
                core = i, lp = i, level = i < 6 ? 1 : 0 }).ToArray();
            CpuTopology.Arrange(topology, true);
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
                    live.tipDetail.Text == still.tipDetail.Text &&
                    live.tipDetail.Text.Contains(F(input.System.Processor(0).Value, "0.0") + "%"),
                    "animations changed readings or tooltip");
            }
            WidgetReplay.Check(live.motionClock != null && live.motionClock.IsEnabled && still.motionClock == null, "one animated and one static view");
            var history = live.state.Cpu.ToArray();
            var tooltip = live.tipDetail.Text;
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
                    live.tipDetail.Text == tooltip, "render must not mutate samples");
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
            string latest = live.tipDetail.Text;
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
            WidgetReplay.Check(live.videoRing.Progress == .25 && live.state.Cpu[59] == 65.125 && live.tipDetail.Text == latest &&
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
