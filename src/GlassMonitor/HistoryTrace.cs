using System;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Media;

namespace GlassMonitor
{
    internal partial class Glass
    {
        // Keep the outgoing point until it clears the left edge of the viewport.
        // Only the shift, final Bezier and dot change between samples.
        sealed class HistoryTrace
        {
            const int VisiblePoints = 45;
            const double Width = 164, Step = Width / (VisiblePoints - 1), Bottom = 3;
            readonly RectangleGeometry clip = new RectangleGeometry(new Rect(0, -24, Width, 29));
            readonly TranslateTransform shift = new TranslateTransform();
            readonly EllipseGeometry dot = new EllipseGeometry(new Point(Width, 0), 2.1, 2.1);
            readonly StreamGeometry tail = new StreamGeometry();
            StreamGeometry body;
            LoadMotion tip;
            double start, previousY;
            bool scrolling, connected, valid;

            public HistoryTrace()
            {
                clip.Freeze();
            }

            static double Y(double percent) { return -19 * percent / 100; }

            public bool Update(ReadOnlyCollection<double> data, int samples, double now, bool animate, bool newSample)
            {
                int last = data.Count - 1;
                double next = data[last];
                if (animate && !newSample && valid == (next >= 0) && (!valid || next == tip.Target))
                    return Advance(now);

                double previous = samples >= 2 ? data[last - 1] : -1;
                valid = samples > 0 && next >= 0;
                connected = valid && previous >= 0;
                if (connected) previousY = Y(previous);
                int first = Math.Max(data.Count - samples, last - VisiblePoints);
                body = BuildBody(data, first, last);
                start = now;
                scrolling = animate && newSample && (body != null || connected);
                if (scrolling && first == last - VisiblePoints)
                {
                    // A completely flat, full window looks identical at every offset.
                    int i = first;
                    while (i < last && data[i] == next) i++;
                    if (i == last) scrolling = false;
                }
                tip.Aim(next, now, scrolling && connected);
                Pose(scrolling ? 0 : 1);
                return scrolling;
            }

            // Exclude the newest sample. Never connect across a missing reading.
            static StreamGeometry BuildBody(ReadOnlyCollection<double> data, int first, int last)
            {
                int i = first;
                while (i + 1 < last && (data[i] < 0 || data[i + 1] < 0)) i++;
                if (i + 1 >= last) return null;
                var path = new StreamGeometry();
                using (var ctx = path.Open())
                {
                    while (i < last)
                    {
                        if (data[i] < 0) { i++; continue; }
                        double x = Width - (last - i) * Step;
                        Point prev = new Point(x, Y(data[i]));
                        ctx.BeginFigure(prev, true, false);
                        for (i++; i < last && data[i] >= 0; i++)
                        {
                            Point p = new Point(Width - (last - i) * Step, Y(data[i]));
                            ctx.BezierTo(new Point(prev.X + Step * .45, prev.Y),
                                new Point(p.X - Step * .45, p.Y), p, true, true);
                            prev = p;
                        }
                        ctx.LineTo(new Point(prev.X, Bottom), false, false);
                        ctx.LineTo(new Point(x, Bottom), false, false);
                    }
                }
                path.Freeze();
                return path;
            }

            public bool Advance(double now)
            {
                if (!scrolling) return false;
                double t = Math.Min(1, Math.Max(0, now - start));
                tip.Advance(now);
                Pose(t);
                scrolling = t < 1;
                return scrolling;
            }

            void Pose(double t)
            {
                double dx = Step * t;
                shift.X = Step - dx;
                if (!valid) return;
                double y = Y(tip.Position);
                dot.Center = new Point(Width, y);
                if (!connected) return;
                double x = Width - Step + dx;
                using (var ctx = tail.Open())
                {
                    ctx.BeginFigure(new Point(Width - Step, previousY), true, false);
                    ctx.BezierTo(new Point(Width - Step + dx * .45, previousY),
                        new Point(x - dx * .45, y), new Point(x, y), true, true);
                    ctx.LineTo(new Point(x, Bottom), false, false);
                    ctx.LineTo(new Point(Width - Step, Bottom), false, false);
                }
            }

            public void Draw(DrawingContext dc, Brush fill, Pen pen, Brush marker, double y)
            {
                dc.PushTransform(new TranslateTransform(72, y));
                dc.PushClip(clip);
                dc.PushTransform(shift);
                if (body != null) dc.DrawGeometry(fill, pen, body);
                if (connected) dc.DrawGeometry(fill, pen, tail);
                dc.Pop();
                dc.Pop();
                if (valid) dc.DrawGeometry(marker, null, dot);
                dc.Pop();
            }
        }
    }
}
