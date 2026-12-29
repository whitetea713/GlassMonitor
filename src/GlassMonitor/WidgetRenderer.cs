using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using System.Globalization;

namespace GlassMonitor
{
    internal partial class Glass : Window
    {
        DrawingContext d;
        readonly System.Collections.Generic.Dictionary<string, Brush> brushes = new System.Collections.Generic.Dictionary<string, Brush>();
        Color C(string s)
        {
            uint n = uint.Parse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            return Color.FromArgb(s.Length == 6 ? (byte)255 : (byte)(n >> 24), (byte)(n >> 16), (byte)(n >> 8), (byte)n);
        }

        Brush B(string s)
        {
            Brush brush;
            if (brushes.TryGetValue(s, out brush))
                return brush;
            brush = new SolidColorBrush(C(s));
            brush.Freeze();
            if (brushes.Count >= 192)
                brushes.Clear();
            return brushes[s] = brush;
        }

        void T(string s, double x, double y, double size, string color, bool bold = false, double align = 0)
        {
            var f = TextRun(s, size, color, bold);
            DrawRun(f, new Point(x - align * f.Width, y));
        }

        void Line(double x, double y, double xx, double yy, string c)
        {
            d.DrawLine(new Pen(B(c), 1), new Point(x, y), new Point(xx, yy));
        }

        const string white = "FAFCFF", soft = "CCDAEB", blue = "81D6FF", green = "74EAC7", purple = "C6AEFF";
        static string F(double n, string fmt)
        {
            return double.IsNaN(n) ? "—" : n.ToString(fmt, CultureInfo.InvariantCulture);
        }

        const string label = "C3E3EBF4", unit = "B5DCE5F1", ink = "F6F9FD";
        static readonly Typeface normal = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        static readonly Typeface medium = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        readonly System.Collections.Generic.Dictionary<Tuple<string, double, string, bool>, FormattedText> runs = new System.Collections.Generic.Dictionary<Tuple<string, double, string, bool>, FormattedText>();
        double runDpi;
        // FormattedText still formats glyphs on each DrawText. Reuse the actual
        // drawing only at the same origin, bounded by the existing DPI cache.
        readonly System.Collections.Generic.Dictionary<Tuple<FormattedText, Point>, DrawingGroup> glyphs =
            new System.Collections.Generic.Dictionary<Tuple<FormattedText, Point>, DrawingGroup>();

        void DrawRun(FormattedText text, Point origin)
        {
            if (Tint != 0 && Tint != 1)
            {
                d.DrawText(text, origin);
                return;
            }
            var key = Tuple.Create(text, origin);
            DrawingGroup group;
            if (!glyphs.TryGetValue(key, out group))
            {
                group = new DrawingGroup();
                using (var context = group.Open()) context.DrawText(text, origin);
                group.Freeze();
                if (glyphs.Count >= 192) glyphs.Clear();
                glyphs[key] = group;
            }
            d.DrawDrawing(group);
        }

        FormattedText TextRun(string value, double sz, string col, bool strong)
        {
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            if (runDpi != dpi)
            {
                runs.Clear();
                glyphs.Clear();
                runDpi = dpi;
            }

            var key = Tuple.Create(value, sz, col, strong);
            FormattedText text;
            if (runs.TryGetValue(key, out text))
                return text;
            text = new FormattedText(value, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, strong ? medium : normal, sz, B(col), dpi);
            if (Tint == 0 || Tint == 1)
            {
                if (runs.Count >= 128)
                {
                    runs.Clear();
                    glyphs.Clear();
                }
                runs[key] = text;
            }

            return text;
        }

        void Pair(string value, string suffix, double x, double baseline, double size, double small, string col, double anchor, double gap)
        {
            var n = TextRun(value, size, col, true);
            var u = TextRun(suffix, small, unit, false);
            x -= (n.Width + gap + u.Width) * anchor;
            DrawRun(n, new Point(x, baseline - n.Baseline));
            DrawRun(u, new Point(x + n.Width + gap, baseline - u.Baseline));
        }

        void History(double[] data, string color, double y)
        {
            const double x = 72, right = 236;
            double step = (right - x) / 59.0;
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                int i = 60 - samples;
                while (i < 60)
                {
                    if (data[i] < 0)
                    {
                        i++;
                        continue;
                    }

                    double start = x + i * step;
                    Point prev = new Point(start, y - 19 * data[i] / 100);
                    ctx.BeginFigure(prev, true, false);
                    for (i++; i < 60 && data[i] >= 0; i++)
                    {
                        Point p = new Point(x + i * step, y - 19 * data[i] / 100);
                        ctx.BezierTo(new Point(prev.X + step * .45, prev.Y), new Point(p.X - step * .45, p.Y), p, true, true);
                        prev = p;
                    }

                    ctx.LineTo(new Point(prev.X, y + 3), false, false);
                    ctx.LineTo(new Point(start, y + 3), false, false);
                }
            }

            var fill = new LinearGradientBrush(C("42" + color), C("01" + color), 90);
            var pen = new Pen(B("D8" + color), 1.4)
            {
                LineJoin = PenLineJoin.Round,
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round
            };
            d.DrawGeometry(fill, pen, g);
            if (data[59] >= 0)
                d.DrawEllipse(B(color), null, new Point(right, y - 19 * data[59] / 100), 2.1, 2.1);
        }

        void Channel(int y, string name, double[] data, double clock, double volts, string heat, string powerText, string accent)
        {
            string c = Accent(accent);
            T(name, 16, y, 10.5, Accent(accent), true);
            Pair(data[59] < 0 ? "—" : F(data[59], "0"), "%", 15, y + 35, 23, 12, ink, 0, 1.2);
            History(data, c, y + 17);
            if (name != "CPU" && current != null && current.asleep)
            {
                T(UiLanguage.Sleeping, 72, y + 22, 10.5, label);
                return;
            }

            if (name != "CPU" && double.IsNaN(clock) && !(volts > 0) && heat.Length == 0 && powerText.Length == 0)
            {
                string title = current == null ? "" : current.card.Name.Replace("NVIDIA GeForce ", "");
                if (TextRun(title, 10.5, label, false).Width > 164)
                {
                    while (title.Length > 0 && TextRun(title + "…", 10.5, label, false).Width > 164)
                        title = title.Substring(0, title.Length - 1);
                    title += "…";
                }

                T(title, 72, y + 22, 10.5, label);
                return;
            }

            double baseline = y + 34;
            Pair(F(clock, "0.00"), "GHz", 71, baseline, 11.5, 9.3, ink, 0, 2);
            if (enhanced == null || BoardSlots.ValidCore(volts))
                Pair(volts > 0 && volts < 3 ? F(volts, "0.000") : "—", "V", 138, baseline, 11.5, 9.5, ink, .5, 1.5);
            Pair(heat.Length == 0 ? "—" : heat.Replace("°C", ""), "°C", 182, baseline, 11.5, 9.5, ink, .5, 1);
            Pair(powerText.Length == 0 ? "—" : powerText.Replace(" W", ""), "W", 238, baseline, 11.5, 9.5, ink, 1, 1.6);
        }

        void Dial(double x, string name, double used, double max, string tint)
        {
            double r = max > 0 ? Math.Min(1, Math.Max(0, used / max)) : 0;
            const double y = 125, rad = 18, w = 4.6;
            d.DrawEllipse(null, new Pen(B("22E3EDFC"), w), new Point(x, y), rad, rad);
            if (r > 0)
            {
                double a = Math.Min(.99999, r) * Math.PI * 2;
                var path = new StreamGeometry();
                using (var ctx = path.Open())
                {
                    ctx.BeginFigure(new Point(x, y - rad), false, false);
                    ctx.ArcTo(new Point(x + rad * Math.Sin(a), y - rad * Math.Cos(a)), new Size(rad, rad), 0, r > .5, SweepDirection.Clockwise, true, false);
                }

                d.DrawGeometry(null, new Pen(B(Accent(tint)), w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, path);
            }

            Pair(max > 0 ? F(100 * r, "0") : "—", "%", x, y + 3.8, r >= .995 ? 9.5 : 11.5, 8, ink, .5, .2);
            T(name, x + 29, y - 17, 10, label, true);
            Pair(max > 0 ? F(used, "0.0") : "—", "GiB", x + 28.5, y + 13, 15, 10, ink, 0, 2.5);
        }

        // Keep the original empty-data layout when no trusted readings are present.
        double cpuVoltage = double.NaN, gpuVoltage = double.NaN;
        sealed class Fan
        {
            public string name { get; set; }
            public double speed { get; set; }
            public DateTime lastSeen;
        }

        readonly System.Collections.Generic.List<Fan> fansShown = new System.Collections.Generic.List<Fan>();
        string Rpm(double n)
        {
            return n >= 0 && n < 30000 ? Math.Round(n).ToString(CultureInfo.InvariantCulture) : "—";
        }

        static readonly Geometry vane = Geometry.Parse("M -1.1,-1.85 C -4.2,-4.8 -1.8,-7.3 2.25,-6.7 C 4.5,-6.3 4.8,-4.3 3.4,-3.2 L 1.15,-1.85 Q 0,-2.3 -1.1,-1.85 Z");
        int settling, fanRows = 0, videoHeight = 54, memoryWait, layoutTicks, proposed = -1;
        bool showVram = true;
        void Fit()
        {
            if (dragging)
                return;
            settling++;
            int rows = (fansShown.Count + 2) / 3;
            int vh = current == null ? 0 : current.asleep ? 27 : 54;
            int request = rows * 100 + vh;
            if (request != proposed)
            {
                proposed = request;
                layoutTicks = 0;
            }

            layoutTicks++;
            if (vramMax > 0)
            {
                showVram = true;
                memoryWait = 0;
            }
            else if (++memoryWait >= 12)
                showVram = false;
            if (settling < 6 || (layoutTicks < 4 && !(inMenu && rows != fanRows && vh == videoHeight)))
                return;
            if (fanRows == rows && videoHeight == vh)
            {
                if (settling >= 12) placement = null;
                return;
            }
            fanRows = rows;
            videoHeight = vh;
            Height = 126 + videoHeight + (rows > 0 ? 32 + 20 * (rows - 1) : 0);
            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (placement != null && !dragging) RestoreScreen(settling >= 12);
                KeepCard();
                SyncLayer();
            }), DispatcherPriority.Loaded);
        }

        void Fans()
        {
            d.PushTransform(new TranslateTransform(22.8, 170.5));
            for (int i = 0; i < 3; i++)
            {
                d.PushTransform(new RotateTransform(i * 120));
                d.DrawGeometry(B(label), null, vane);
                d.Pop();
            }

            d.DrawEllipse(B(label), null, new Point(0, 0), 1.4, 1.4);
            d.Pop();
            T("RPM", 32, 164, 9, unit, true);
            int count = Math.Min(fansShown.Count, fanRows * 3);
            for (int row = 0, i = 0; row < fanRows && i < count; row++)
            {
                int cols = (int)Math.Ceiling((count - i) / (double)(fanRows - row));
                for (int j = 0; j < cols; j++, i++)
                {
                    var fan = fansShown[i];
                    double end = cols == 1 ? 181 : cols == 2 ? 137 + 90 * j : 110 + 64 * j;
                    string name = fan.name;
                    int duplicate = 0, total = 0;
                    for (int k = 0; k < count; k++)
                        if (fansShown[k].name == name)
                        {
                            total++;
                            if (k <= i)
                                duplicate++;
                        }

                    if (total > 1)
                        name += duplicate;
                    double size = 9.3;
                    while (size > 7 && TextRun(name, size, label, true).Width > 31)
                        size -= .4;
                    T(name, end - 30.5, 163.5 + 20 * row, size, label, true, 1);
                    T(Rpm(fan.speed), end, 161.5 + 20 * row, fan.speed >= 10000 ? 10 : 11.6, ink, true, 1);
                }
            }
        }

        void Rule(double y, byte alpha)
        {
            double scale = VisualTreeHelper.GetDpi(this).DpiScaleY;
            y = (Math.Floor(y * scale) + .5) / scale;
            d.DrawLine(new Pen(B(alpha.ToString("X2") + "EDF4FF"), 1 / scale), new Point(16, y), new Point(238, y));
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            d = dc;
            double scale = VisualTreeHelper.GetDpi(this).DpiScaleX, px = 1 / scale;
            var glass = new LinearGradientBrush(C("A0344254"), C("B00D1522"), 65);
            var edge = new LinearGradientBrush(C("5FFFFFFF"), C("1CFFFFFF"), 60);
            d.DrawRoundedRectangle(glass, new Pen(edge, px), new Rect(1, 1, 252, Height - 2), 21, 21);
            Channel(9, "CPU", cpu, cpuGHz, cpuVoltage, cpuT, cpuW, "87D7FF");
            Activity();
            if (videoHeight == 54)
                Channel(76, current != null && current.card.Integrated ? "iGPU" : "GPU", graphics, gpuGHz, gpuVoltage, temp, power, "76E8C6");
            else if (videoHeight == 27 && current != null && current.asleep)
            {
                T(current.card.Integrated ? "iGPU" : "GPU", 16, 76, 10.5, Accent("76E8C6"), true);
                T(UiLanguage.Sleeping, 238, 75, 10.5, label, false, 1);
                string model = current.card.Name.Replace("NVIDIA GeForce ", "");
                if (TextRun(model, 10.5, label, false).Width <= 166 - TextRun(UiLanguage.Sleeping, 10.5, label, false).Width - 10)
                    T(model, 72, 75, 10.5, label);
            }
            else if (videoHeight == 27 && current != null)
            {
                T(current.card.Integrated ? "iGPU" : "GPU", 16, 75, 10.5, Accent("76E8C6"), true);
                History(graphics, Accent("76E8C6"), 88);
            }

            d.PushTransform(new TranslateTransform(0, videoHeight - 32));
            Rule(videoHeight == 27 ? 98 : 96, 28);
            bool dual = showVram && videoHeight == 54;
            if (dual)
                Dial(36, current != null && current.unified ? "SHARED" : "VRAM", vram, vramMax, "76E8C6");
            Dial(dual ? 155 : 91, "RAM", ram, ramMax, "C2A7FF");
            if (fanRows > 0)
            {
                Rule(154, 32);
                Fans();
            }

            d.Pop();
            d = null;
        }
    }
}
