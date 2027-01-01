using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace GlassMonitor
{
    internal partial class Glass
    {
        // One timer while geometry is moving. Elapsed time determines the pose,
        // so a late dispatcher tick never accumulates work or slows the response.
        DispatcherTimer motionClock;
        readonly Ring ramRing = new Ring(), videoRing = new Ring();
        static double MotionTime { get { return (double)Stopwatch.GetTimestamp() / Stopwatch.Frequency; } }

        readonly HistoryTrace cpuTrace = new HistoryTrace(), gpuTrace = new HistoryTrace();

        void UpdateMotion(bool animate, bool newSample = false)
        {
            double now = MotionTime;
            bool moving = cpuTrace.Update(state.Cpu, state.Samples, now, animate, newSample);
            moving |= gpuTrace.Update(state.Graphics, state.Samples, now, animate && videoHeight != 0 && !state.Asleep, newSample);
            foreach (var bar in bars)
            {
                double first = state.ProcessorLoad(bar.index);
                moving |= bar.sibling == null ? bar.SetTarget(first, now, animate)
                    : bar.SetTarget(first, state.ProcessorLoad(bar.index + 1), now, animate);
            }
            moving |= ramRing.SetTarget(state.Ram, state.RamMax, now, animate);
            moving |= videoRing.SetTarget(state.Vram, state.VramMax, now, animate && showVram && videoHeight == 54);
            if (!moving)
            {
                StopMotion();
                return;
            }

            if (motionClock == null)
            {
                motionClock = new DispatcherTimer(DispatcherPriority.Render);
                motionClock.Tick += MotionTick;
            }
            var interval = TimeSpan.FromMilliseconds(1000.0 / (hover || inMenu ? 60 : 30));
            if (motionClock.Interval != interval) motionClock.Interval = interval;
            motionClock.Start();
        }

        void MotionTick(object sender, EventArgs args)
        {
            double now = MotionTime;
            bool moving = cpuTrace.Advance(now) | gpuTrace.Advance(now);
            moving |= ramRing.Advance(now) | videoRing.Advance(now);
            foreach (var bar in bars) moving |= bar.Advance(now);
            if (!moving) StopMotion();
        }

        void StopMotion()
        {
            if (motionClock != null) motionClock.Stop();
        }

        // A step reaches 90% at exactly 380/480 ms. From there, fade out
        // the residual so both position and slope settle at the sample boundary.
        // All distances are percentages, independent of plot or core row height.
        struct LoadMotion
        {
            double start, from, t90;
            public double Position, Target;
            public bool Moving { get { return t90 > 0; } }

            public void Aim(double next, double now, bool animate)
            {
                if (Moving) Advance(now);
                if (animate && Target == next) return;
                Target = next;
                if (!animate || Position == next)
                {
                    Position = next;
                    t90 = 0;
                    return;
                }
                // Start from the current pose, never carry velocity past a turn.
                start = now;
                from = Position;
                t90 = next > from ? .380 : .480;
            }

            public void Advance(double now)
            {
                if (!Moving) return;
                double t = Math.Max(0, now - start);
                if (t >= 1)
                {
                    Position = Target;
                    t90 = 0;
                    return;
                }
                double a = 3.889720169867429 * t / t90;
                double remaining = (1 + a) * Math.Exp(-a);
                if (t > t90)
                {
                    double u = (t - t90) / (1 - t90);
                    remaining *= 1 - u * u * (3 - 2 * u);
                }
                // The same normalized cutoff for every height keeps the tip
                // and bars in phase. Even a full swing has under .01 DIP left.
                if (remaining < .0005)
                {
                    Position = Target;
                    t90 = 0;
                }
                else Position = from + (Target - from) * (1 - remaining);
            }
        }

        sealed class Ring
        {
            const double Radius = 18;
            readonly ArcSegment arc;
            public readonly PathGeometry Path;
            double capacity, start, duration, from, target;
            public double Progress { get; private set; }

            public Ring()
            {
                arc = new ArcSegment { Size = new Size(Radius, Radius), SweepDirection = SweepDirection.Clockwise };
                var figure = new PathFigure { StartPoint = new Point(0, -Radius), IsFilled = false };
                figure.Segments.Add(arc);
                Path = new PathGeometry();
                Path.Figures.Add(figure);
                SetProgress(0);
            }

            void SetProgress(double value)
            {
                Progress = value;
                double a = Math.Min(.99999, value) * Math.PI * 2;
                arc.Point = new Point(Radius * Math.Sin(a), -Radius * Math.Cos(a));
                arc.IsLargeArc = value > .5;
                arc.IsStroked = value > 0;
            }

            public bool SetTarget(double used, double max, double now, bool animate)
            {
                if (duration > 0) Advance(now);
                if (!(max > 0) || double.IsNaN(used)) max = 0;
                double next = max > 0 ? Math.Min(1, Math.Max(0, used / max)) : 0;
                if (animate && capacity == max && next == target) return duration > 0;
                bool snap = !animate || capacity != max || Math.Abs(next - Progress) < .01;
                capacity = max;
                target = next;
                if (snap)
                {
                    duration = 0;
                    if (Progress != next) SetProgress(next);
                    return false;
                }
                from = Progress;
                start = now;
                duration = next > from ? .350 : from - next > .20 ? .700 : .450;
                return true;
            }

            public bool Advance(double now)
            {
                if (duration == 0) return false;
                double t = Math.Max(0, now - start) / duration;
                if (t >= 1)
                {
                    SetProgress(target);
                    duration = 0;
                    return false;
                }
                SetProgress(from + (target - from) * t * t * (3 - 2 * t));
                return true;
            }
        }
    }
}
