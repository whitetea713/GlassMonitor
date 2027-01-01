using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Threading;

namespace GlassMonitor
{
    internal partial class Glass : Window
    {
        const double rowY = 48.5, barH = 18;
        ThreadBar[] bars;

        // Only geometry follows the load transition. Tooltips read WidgetState directly.
        sealed class ThreadBar
        {
            public readonly ProcessorInfo info;
            public readonly int index;
            readonly bool multipleGroups;
            public Rect box;
            public bool first;
            public RectangleGeometry fill;
            LoadMotion motion;
            public bool HasTarget { get; private set; }

            public ThreadBar(ProcessorInfo info, int index, bool multipleGroups)
            {
                this.info = info;
                this.index = index;
                this.multipleGroups = multipleGroups;
            }

            public string Kind
            {
                get
                {
                    if (info.tag == "P") return UiLanguage.Text("性能核 · P-Core", "Performance core · P-Core");
                    if (info.tag == "E") return UiLanguage.Text("能效核 · E-Core", "Efficiency core · E-Core");
                    if (info.tag.Length > 0) return UiLanguage.Text("系统能效类 ", "Efficiency class ") + info.level;
                    return info.level < 0 ? UiLanguage.Text("未识别", "Unknown core type") : UiLanguage.Text("统一类型", "Uniform core type");
                }
            }

            public string Id(int index)
            {
                return (multipleGroups ? info.group + ":" : "") + (index < 0 ? "—" : index.ToString());
            }

            public bool SetTarget(double value, double now, bool animate)
            {
                if (double.IsNaN(value))
                {
                    motion = default(LoadMotion);
                    HasTarget = false;
                    return false;
                }
                motion.Aim(value, now, animate && HasTarget);
                HasTarget = true;
                return DrawHeight();
            }

            public bool Advance(double now)
            {
                if (!motion.Moving) return false;
                motion.Advance(now);
                return DrawHeight();
            }

            bool DrawHeight()
            {
                double h = motion.Position * box.Height / 100;
                if (fill.Rect.Height != h)
                    fill.Rect = new Rect(box.X, box.Bottom - h, box.Width, h);
                return motion.Moving;
            }
        }

        void PrepareBars(ProcessorInfo[] processors, bool multipleGroups)
        {
            bars = new ThreadBar[processors.Length];
            for (int i = 0; i < processors.Length; i++)
                bars[i] = new ThreadBar(processors[i], i, multipleGroups);
            PlaceBars();
        }

        static bool Siblings(ThreadBar a, ThreadBar b)
        {
            return a.info.core >= 0 && a.info.group == b.info.group && a.info.core == b.info.core;
        }

        void PlaceBars()
        {
            if (bars.Length == 0)
                return;
            // Keep the compact 18 DIP strip. Balance rows only at high thread counts.
            int rows = Math.Min(5, (bars.Length + 47) / 48), start = 0;
            double gap = rows > 2 ? .8 : 1.5, height = (barH - gap * (rows - 1)) / rows;
            for (int row = 0; row < rows && start < bars.Length; row++)
            {
                int end = start + (bars.Length - start + rows - row - 1) / (rows - row);
                while (end < bars.Length && Siblings(bars[end - 1], bars[end]))
                    end++;
                LayoutRow(start, end, rowY + row * (height + gap), height, rows);
                start = end;
            }
        }

        void LayoutRow(int start, int end, double y, double height, int rows)
        {
            double reserved = 0, groupSpace = 0, units = 0;
            double[] gap = new double[bars.Length];
            for (int i = start; i < end; i++)
            {
                var b = bars[i];
                var prev = i == start ? null : bars[i - 1];
                b.first = prev == null || prev.info.level != b.info.level;
                if (b.first)
                {
                    gap[i] = (prev == null ? 0 : rows > 1 ? 4 : 10) + (b.info.tag == "" || rows > 2 ? 0 : b.info.tag.Length == 1 ? 11 : 7 * b.info.tag.Length + 4);
                    groupSpace += gap[i];
                }
                else
                {
                    int n = end - start;
                    double physical = n <= 8 ? 4 : n <= 16 ? 2.9 : n <= 24 ? 2.2 : n <= 32 ? 1.9 : 1.6;
                    gap[i] = Siblings(b, prev) ? Math.Min(.85, physical * .31) : physical;
                }

                reserved += gap[i];
                units += b.info.tag == "P" ? 1.2 : 1;
            }

            double between = reserved - groupSpace;
            double factor = between > 0 ? Math.Min(1, Math.Max(12, 70 - groupSpace) / between) : 1;
            double groupFactor = groupSpace > 0 ? Math.Min(1, 112 / groupSpace) : 1;
            double baseWidth = (222 - between * factor - groupSpace * groupFactor) / units, x = 16;
            for (int i = start; i < end; i++)
            {
                var b = bars[i];
                x += gap[i] * (b.first ? groupFactor : factor);
                double w = baseWidth * (b.info.tag == "P" ? 1.2 : 1);
                b.box = new Rect(x, y, w, height);
                x += w;
                bool paired = i > start && Siblings(b, bars[i - 1]) || i + 1 < end && Siblings(b, bars[i + 1]);
                double r = Math.Min(height * .32, Math.Min(paired ? 1.15 : 1.8, w * .32));
                b.fill = new RectangleGeometry(new Rect(b.box.Left, b.box.Bottom, w, 0), r, r);
            }
        }

        void Activity()
        {
            var track = B("20DDEAF8");
            var fill = B(Accent("87D7FF"));
            var highlight = B("4487D7FF");
            var rim = new Pen(B("7FDCF2FF"), .7);
            foreach (var b in bars)
            {
                if (b.first && b.info.tag.Length > 0 && b.box.Width > 1 && b.box.Height >= 8)
                {
                    double labelWidth = b.info.tag.Length == 1 ? 11 : 7 * b.info.tag.Length + 4;
                    if (b.box.Left - labelWidth >= 15.9 && (b == bars[0] || b.box.Left - labelWidth <= 16.1 || b.box.Left - labelWidth >= bars[b.index - 1].box.Right))
                        T(b.info.tag, b.box.Left - 4, b.box.Top + (b.box.Height >= 12 ? 2.2 : -1.2), b.box.Height >= 12 ? 9.5 : 7.5, label, true, 1);
                }

                bool focus = b == targetBar;
                d.DrawRoundedRectangle(focus ? highlight : track, focus ? rim : null, b.box, b.fill.RadiusX, b.fill.RadiusY);
                if (b.HasTarget)
                    d.DrawGeometry(fill, null, b.fill);
            }
        }

        ThreadBar targetBar;
        System.Windows.Controls.Primitives.Popup hint;
        TextBlock tipLine, tipDetail;
        DispatcherTimer delay;
        void HideBar()
        {
            if (delay != null)
                delay.Stop();
            if (hint != null)
                hint.IsOpen = false;
            if (targetBar != null)
            {
                targetBar = null;
                InvalidateVisual();
            }
        }

        void BarText()
        {
            if (targetBar == null)
                return;
            var b = targetBar;
            tipLine.Text = UiLanguage.Text("物理核心 ", "Physical core ") + b.Id(b.info.core) + UiLanguage.Text("    ·    逻辑处理器 ", "    ·    Logical processor ") + b.Id(b.info.lp);
            double load = state.ProcessorLoad(b.index);
            tipDetail.Text = b.Kind + "     " + (double.IsNaN(load) ? UiLanguage.Text("采样中", "Sampling…") : F(load, "0.0") + "%");
        }

        void LocateBar(Point p)
        {
            if (quiet || inMenu || p.Y < rowY || p.Y > rowY + barH)
            {
                HideBar();
                return;
            }

            ThreadBar hit = null;
            foreach (var b in bars)
                if (b.box.Contains(p))
                {
                    hit = b;
                    break;
                }

            if (hit == targetBar)
                return;
            if (hit == null)
            {
                HideBar();
                return;
            }

            targetBar = hit;
            InvalidateVisual();
            BarText();
            hint.PlacementRectangle = hit.box;
            if (!hint.IsOpen)
            {
                delay.Stop();
                delay.Start();
            }
        }

        void BindBars()
        {
            tipLine = new TextBlock
            {
                FontSize = 11,
                Foreground = B("E6EDF6"),
                FontWeight = FontWeights.SemiBold
            };
            tipDetail = new TextBlock
            {
                FontSize = 11,
                Foreground = B("AEDFFF"),
                Margin = new Thickness(0, 3, 0, 0)
            };
            var stack = new StackPanel();
            stack.Children.Add(tipLine);
            stack.Children.Add(tipDetail);
            hint = new System.Windows.Controls.Primitives.Popup
            {
                PlacementTarget = this,
                Placement = System.Windows.Controls.Primitives.PlacementMode.Custom,
                CustomPopupPlacementCallback = PlaceHint,
                AllowsTransparency = true,
                StaysOpen = true,
                Focusable = false,
                IsHitTestVisible = false,
                Child = new Border
                {
                    Child = stack,
                    MinWidth = 176,
                    Background = B("F21A2331"),
                    BorderBrush = B("32FFFFFF"),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(9),
                    Padding = new Thickness(11, 7, 11, 8)
                }
            };
            delay = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(220)
            };
            delay.Tick += delegate
            {
                delay.Stop();
                if (targetBar != null && IsMouseOver && !inMenu)
                    hint.IsOpen = true;
            };
            MouseMove += delegate (object s, System.Windows.Input.MouseEventArgs e)
            {
                ResumeHover();
                if (e.LeftButton == System.Windows.Input.MouseButtonState.Released)
                    LocateBar(e.GetPosition(this));
            };
            MouseLeave += delegate
            {
                HideBar();
            };
            PreviewMouseDown += delegate
            {
                HideBar();
            };
            LocationChanged += delegate
            {
                HideBar();
            };
            Closed += delegate
            {
                HideBar();
            };
        }
    }
}
