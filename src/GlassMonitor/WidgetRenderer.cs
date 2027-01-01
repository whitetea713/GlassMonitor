using System;
using System.Collections.ObjectModel;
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

        const string label = "C3E3EBF4"; // Menu text keeps its own contrast.
        const string muted = "D9E5F0", unit = "C5D4E4", ink = "FBFDFF";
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

        void History(ReadOnlyCollection<double> data, string color, double y)
        {
            var trace = data == state.Cpu ? cpuTrace : gpuTrace;
            // A common vertical gradient keeps the moving tail joined to the history.
            var fill = new LinearGradientBrush(C("42" + color), C("01" + color),
                new Point(0, -19), new Point(0, 3)) { MappingMode = BrushMappingMode.Absolute };
            var pen = new Pen(B("D8" + color), 1.55)
            {
                LineJoin = PenLineJoin.Round,
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round
            };
            trace.Draw(d, fill, pen, B(color), y);
        }

        void Channel(int y, string name, ReadOnlyCollection<double> data, double clock, double volts, double heat, double watts, string accent)
        {
            string c = Accent(accent);
            T(name, 16, y, 10.5, Accent(accent), true);
            Pair(data[59] < 0 ? "—" : F(data[59], "0"), "%", 15, y + 35, 23, 12, ink, 0, 1.2);
            History(data, c, y + 17);
            if (name != "CPU" && state.Resting)
            {
                T(ActivityText(state.Activity), 72, y + 22, 10.5, muted);
                return;
            }

            if (name != "CPU" && double.IsNaN(clock) && !(volts > 0) && double.IsNaN(heat) && double.IsNaN(watts))
            {
                string title = state.GpuName;
                if (TextRun(title, 10.5, muted, false).Width > 164)
                {
                    while (title.Length > 0 && TextRun(title + "…", 10.5, muted, false).Width > 164)
                        title = title.Substring(0, title.Length - 1);
                    title += "…";
                }

                T(title, 72, y + 22, 10.5, muted);
                return;
            }

            double baseline = y + 34;
            Pair(F(clock, "0.00"), "GHz", 71, baseline, 11.5, 9.3, ink, 0, 2);
            if (!state.Enhanced || !double.IsNaN(volts))
                Pair(volts > 0 && volts < 3 ? F(volts, "0.000") : "—", "V", 138, baseline, 11.5, 9.5, ink, .5, 1.5);
            Pair(F(heat, "0"), "°C", 182, baseline, 11.5, 9.5, ink, .5, 1);
            Pair(F(watts, "0"), "W", 238, baseline, 11.5, 9.5, ink, 1, 1.6);
        }

        // The arc owns the visual position. Both labels use the latest sample.
        void Dial(double x, string name, double used, double max, Ring ring, string tint)
        {
            const double y = 125, rad = 18, w = 4.6;
            double r = max > 0 ? Math.Min(1, Math.Max(0, used / max)) : 0;
            d.DrawEllipse(null, new Pen(B("22E3EDFC"), w), new Point(x, y), rad, rad);
            if (r > 0 || ring.Progress > 0)
            {
                d.PushTransform(new TranslateTransform(x, y));
                d.DrawGeometry(null, new Pen(B(Accent(tint)), w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, ring.Path);
                d.Pop();
            }
            Pair(max > 0 ? F(100 * r, "0") : "—", "%", x, y + 3.8, r >= .995 ? 9.5 : 11.5, 8, ink, .5, .2);
            T(name, x + 29, y - 17, 10, muted, true);
            Pair(max > 0 ? F(used, "0.0") : "—", "GiB", x + 28.5, y + 13, 15, 10, ink, 0, 2.5);
        }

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
            int rows = (state.Fans.Count + 2) / 3;
            int vh = !state.HasGpu ? 0 : state.Resting ? 27 : 54;
            int request = rows * 100 + vh;
            if (request != proposed)
            {
                proposed = request;
                layoutTicks = 0;
            }

            layoutTicks++;
            if (state.VramMax > 0)
            {
                showVram = true;
                memoryWait = 0;
            }
            else if (++memoryWait >= 12)
                showVram = false;
            // The mobile filter already confirmed the wakeup. Do not add four
            // more ticks with an empty compact row before showing game readings.
            bool woke = videoHeight == 27 && vh == 54 && state.HasMobileLoad;
            if (settling < 6 || (layoutTicks < 4 && !woke && !(inMenu && rows != fanRows && vh == videoHeight)))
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
                d.DrawGeometry(B(muted), null, vane);
                d.Pop();
            }

            d.DrawEllipse(B(muted), null, new Point(0, 0), 1.4, 1.4);
            d.Pop();
            var rpm = TextRun("RPM", 9, unit, true);
            DrawRun(rpm, new Point(32, 164));
            int count = Math.Min(state.Fans.Count, fanRows * 3);
            for (int row = 0, i = 0; row < fanRows && i < count; row++)
            {
                int cols = (int)Math.Ceiling((count - i) / (double)(fanRows - row));
                for (int j = 0; j < cols; j++, i++)
                {
                    var fan = state.Fans[i];
                    double end = cols == 1 ? 181 : cols == 2 ? 137 + 90 * j : 110 + 64 * j;
                    string name = fan.name;
                    int duplicate = 0, total = 0;
                    for (int k = 0; k < count; k++)
                        if (state.Fans[k].name == name)
                        {
                            total++;
                            if (k <= i)
                                duplicate++;
                        }

                    if (total > 1)
                        name += duplicate;
                    // A long position label must also clear the RPM heading.
                    double maxWidth = i == 0 ? Math.Min(31, end - 30.5 - 32 - rpm.Width - 3) : 31;
                    double size = 9.3;
                    while (size > 7 && TextRun(name, size, muted, true).Width > maxWidth)
                        size -= .4;
                    T(name, end - 30.5, 163.5 + 20 * row, size, muted, true, 1);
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
            var glass = new LinearGradientBrush(C("C02B3A4D"), C("BD0D1522"), 65);
            var edge = new LinearGradientBrush(C("5FFFFFFF"), C("1CFFFFFF"), 60);
            d.DrawRoundedRectangle(glass, new Pen(edge, px), new Rect(1, 1, 252, Height - 2), 21, 21);
            Channel(9, "CPU", state.Cpu, state.CpuGHz, state.CpuVoltage, state.CpuTemperature, state.CpuPower, "87D7FF");
            Activity();
            if (videoHeight == 54)
                Channel(76, state.Integrated ? "iGPU" : "GPU", state.Graphics,
                    state.GpuGHz, state.GpuVoltage, Math.Round(state.GpuTemperature), Math.Round(state.GpuPower), "76E8C6");
            else if (videoHeight == 27 && state.Resting)
            {
                T(state.Integrated ? "iGPU" : "GPU", 16, 76, 10.5, Accent("76E8C6"), true);
                string status = ActivityText(state.Activity);
                T(status, 238, 75, 10.5, muted, false, 1);
                string model = state.GpuName;
                if (TextRun(model, 10.5, muted, false).Width <= 166 - TextRun(status, 10.5, muted, false).Width - 10)
                    T(model, 72, 75, 10.5, muted);
            }
            else if (videoHeight == 27 && state.HasGpu)
            {
                T(state.Integrated ? "iGPU" : "GPU", 16, 75, 10.5, Accent("76E8C6"), true);
                History(state.Graphics, Accent("76E8C6"), 88);
            }

            d.PushTransform(new TranslateTransform(0, videoHeight - 32));
            Rule(videoHeight == 27 ? 98 : 96, 28);
            bool dual = showVram && videoHeight == 54;
            if (dual)
                Dial(36, state.Unified ? "SHARED" : "VRAM", state.Vram, state.VramMax, videoRing, "76E8C6");
            Dial(dual ? 155 : 91, "RAM", state.Ram, state.RamMax, ramRing, "C2A7FF");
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
