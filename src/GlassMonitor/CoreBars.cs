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
        static bool Siblings(ThreadBar a, ThreadBar b)
        {
            return a.core >= 0 && a.group == b.group && a.core == b.core;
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
                b.first = prev == null || prev.level != b.level;
                if (b.first)
                {
                    gap[i] = (prev == null ? 0 : rows > 1 ? 4 : 10) + (b.tag == "" || rows > 2 ? 0 : b.tag.Length == 1 ? 11 : 7 * b.tag.Length + 4);
                    groupSpace += gap[i];
                }
                else
                {
                    int n = end - start;
                    double physical = n <= 8 ? 4 : n <= 16 ? 2.9 : n <= 24 ? 2.2 : n <= 32 ? 1.9 : 1.6;
                    gap[i] = Siblings(b, prev) ? Math.Min(.85, physical * .31) : physical;
                }

                reserved += gap[i];
                units += b.tag == "P" ? 1.2 : 1;
            }

            double between = reserved - groupSpace;
            double factor = between > 0 ? Math.Min(1, Math.Max(12, 70 - groupSpace) / between) : 1;
            double groupFactor = groupSpace > 0 ? Math.Min(1, 112 / groupSpace) : 1;
            double baseWidth = (222 - between * factor - groupSpace * groupFactor) / units, x = 16;
            for (int i = start; i < end; i++)
            {
                var b = bars[i];
                x += gap[i] * (b.first ? groupFactor : factor);
                double w = baseWidth * (b.tag == "P" ? 1.2 : 1);
                b.box = new Rect(x, y, w, height);
                x += w;
                bool paired = i > start && Siblings(b, bars[i - 1]) || i + 1 < end && Siblings(b, bars[i + 1]);
                double r = Math.Min(height * .32, Math.Min(paired ? 1.15 : 1.8, w * .32));
                b.fill = new RectangleGeometry(new Rect(b.box.Left, b.box.Bottom, w, 0), r, r);
            }
        }

        void Sample(ThreadBar b, double n)
        {
            if (double.IsNaN(n) || double.IsInfinity(n))
            {
                b.load = double.NaN;
                return;
            }

            double value = Math.Min(100, Math.Max(0, n));
            double h = value * b.box.Height / 100;
            var next = new Rect(b.box.X, b.box.Bottom - h, b.box.Width, h);
            if (!SystemParameters.ClientAreaAnimation || double.IsNaN(b.load) || Math.Abs(value - b.load) * b.box.Height < 65)
            {
                b.fill.BeginAnimation(RectangleGeometry.RectProperty, null);
                b.fill.Rect = next;
            }
            else
            {
                var anim = new System.Windows.Media.Animation.RectAnimation(b.fill.Rect, next, TimeSpan.FromMilliseconds(value > b.load ? 95 : 155));
                // Limit background animation work on high-refresh displays.
                if (!hover && !inMenu)
                    System.Windows.Media.Animation.Timeline.SetDesiredFrameRate(anim, 60);
                anim.EasingFunction = new System.Windows.Media.Animation.QuadraticEase
                {
                    EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut
                };
                b.fill.BeginAnimation(RectangleGeometry.RectProperty, anim);
            }

            b.load = value;
        }

        void Activity()
        {
            var track = B("20DDEAF8");
            var fill = B(Accent("87D7FF"));
            var highlight = B("4487D7FF");
            var rim = new Pen(B("7FDCF2FF"), .7);
            foreach (var b in bars)
            {
                if (b.first && b.tag.Length > 0 && b.box.Width > 1 && b.box.Height >= 8)
                {
                    double labelWidth = b.tag.Length == 1 ? 11 : 7 * b.tag.Length + 4;
                    if (b.box.Left - labelWidth >= 15.9 && (b == bars[0] || b.box.Left - labelWidth <= 16.1 || b.box.Left - labelWidth >= bars[Array.IndexOf(bars, b) - 1].box.Right))
                        T(b.tag, b.box.Left - 4, b.box.Top + (b.box.Height >= 12 ? 2.2 : -1.2), b.box.Height >= 12 ? 9.5 : 7.5, label, true, 1);
                }

                bool focus = b == targetBar;
                d.DrawRoundedRectangle(focus ? highlight : track, focus ? rim : null, b.box, b.fill.RadiusX, b.fill.RadiusY);
                if (!double.IsNaN(b.load))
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
            tipLine.Text = UiLanguage.Text("物理核心 ", "Physical core ") + b.Id(b.core) + UiLanguage.Text("    ·    逻辑处理器 ", "    ·    Logical processor ") + b.Id(b.lp);
            tipDetail.Text = b.Kind + "     " + (double.IsNaN(b.load) ? UiLanguage.Text("采样中", "Sampling…") : F(b.load, "0.0") + "%");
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
