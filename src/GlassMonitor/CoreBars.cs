using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Threading;

namespace GlassMonitor
{
    internal partial class Glass : Window
    {
        const double rowY = 48.5, barH = 18;
        CoreBar[] bars;
        int logicalCount;
        double rowPadding;

        // Only geometry follows the load transition. Tooltips read WidgetState directly.
        sealed class CoreBar
        {
            public readonly ProcessorInfo info, sibling;
            public readonly int index;
            readonly bool multipleGroups;
            public Rect box;
            public double labelWidth;
            public bool first;
            public RectangleGeometry track, fill, overlap;
            LoadMotion high, low;
            public bool HasTarget { get; private set; }
            public bool HasOverlap { get; private set; }

            public CoreBar(ProcessorInfo info, int index, bool multipleGroups, ProcessorInfo sibling = null)
            {
                this.info = info;
                this.sibling = sibling;
                this.index = index;
                this.multipleGroups = multipleGroups;
            }

            public string Kind
            {
                get
                {
                    if (info.tag == "P") return sibling == null ? UiLanguage.Text("性能核 · P-Core", "Performance core · P-Core")
                        : UiLanguage.Text("性能核 P-Core", "P-Core");
                    if (info.tag == "E") return sibling == null ? UiLanguage.Text("能效核 · E-Core", "Efficiency core · E-Core")
                        : UiLanguage.Text("能效核 E-Core", "E-Core");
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
                return SetTarget(value, double.NaN, now, animate);
            }

            public bool SetTarget(double a, double b, double now, bool animate)
            {
                // Sort the samples, never the animated heights or processor IDs.
                bool both = !double.IsNaN(a) && !double.IsNaN(b);
                double top = both ? Math.Max(a, b) : double.IsNaN(a) ? b : a;
                bool transition = animate && HasTarget && both == HasOverlap;
                HasTarget = !double.IsNaN(top);
                HasOverlap = both;
                if (HasTarget) high.Aim(top, now, transition);
                else high = default(LoadMotion);
                if (both) low.Aim(Math.Min(a, b), now, transition);
                else low = default(LoadMotion);
                return DrawHeight();
            }

            public bool Advance(double now)
            {
                if (!high.Moving && !low.Moving) return false;
                high.Advance(now);
                low.Advance(now);
                return DrawHeight();
            }

            bool DrawHeight()
            {
                if (HasTarget) HeightOf(fill, high.Position);
                if (HasOverlap) HeightOf(overlap, low.Position);
                return high.Moving || low.Moving;
            }

            void HeightOf(RectangleGeometry layer, double load)
            {
                double h = load * box.Height / 100;
                if (layer.Rect.Height != h)
                    layer.Rect = new Rect(box.X, box.Bottom - h, box.Width, h);
            }
        }

        void PrepareBars(ProcessorInfo[] processors, bool multipleGroups)
        {
            // Inventory is ordered by class, group, physical core and LP. Keep
            // indices into that same unmodified array for the sampler and hints.
            logicalCount = processors.Length;
            var cells = new List<CoreBar>(logicalCount);
            for (int i = 0; i < logicalCount;)
            {
                int end = i + 1;
                var a = processors[i];
                while (end < logicalCount && processors[end].group == a.group && processors[end].core == a.core)
                    end++;
                var b = end == i + 2 ? processors[i + 1] : null;
                if (b != null && a.group >= 0 && a.core >= 0 && a.level >= 0 && a.level == b.level &&
                    a.tag == b.tag && a.lp >= 0 && a.lp < b.lp && b.lp < 64)
                    cells.Add(new CoreBar(a, i, multipleGroups, b));
                else
                    for (int j = i; j < end; j++)
                        cells.Add(new CoreBar(processors[j], j, multipleGroups));
                i = end;
            }
            bars = cells.ToArray();
            PlaceBars();
        }

        void PlaceBars()
        {
            if (bars.Length == 0)
                return;
            // Keep the compact 18 DIP strip. Balance rows only at high core counts.
            int rows = Math.Min(5, (bars.Length + 47) / 48), start = 0;
            double gap = rows > 2 ? .8 : 1.5, height = (barH - gap * (rows - 1)) / rows;
            rowPadding = gap / 2;
            for (int row = 0; row < rows && start < bars.Length; row++)
            {
                int end = start + (bars.Length - start + rows - row - 1) / (rows - row);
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
                    gap[i] = n <= 4 ? 6 : n <= 8 ? 4.3 : n <= 12 ? 3.4 : n <= 20 ? 2.7 : n <= 32 ? 1.9 : 1.6;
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
                double r = Math.Min(height * .32, Math.Min(2.05, w * .21));
                b.track = new RectangleGeometry(b.box, r, r);
                b.track.Freeze();
                var empty = new Rect(b.box.Left, b.box.Bottom, w, 0);
                b.fill = new RectangleGeometry(empty);
                if (b.sibling != null) b.overlap = new RectangleGeometry(empty);
                if (b.first && b.info.tag.Length > 0 && w > 1 && height >= 8)
                {
                    double width = b.info.tag.Length == 1 ? 11 : 7 * b.info.tag.Length + 4;
                    if (b.box.Left - width >= (i == start ? 16 : bars[i - 1].box.Right) - .01)
                        b.labelWidth = width;
                }
            }
        }

        void Activity()
        {
            var track = B("13D5E8FB");
            var single = B(Accent("649AB9", "9DAAB8"));
            var bright = B(Accent("A2E5FF", "F7FBFF"));
            foreach (var b in bars)
            {
                if (b.labelWidth > 0)
                    T(b.info.tag, b.box.Left - 4, b.box.Top + (b.box.Height >= 12 ? 2.2 : -1.2), b.box.Height >= 12 ? 9.5 : 7.5, muted, true, 1);

                d.DrawGeometry(track, null, b.track);
                if (b.HasTarget)
                {
                    d.PushClip(b.track);
                    d.DrawGeometry(b.sibling == null ? bright : single, null, b.fill);
                    if (b.HasOverlap) d.DrawGeometry(bright, null, b.overlap);
                    d.Pop();
                }
                if (b == targetBar)
                {
                    var outer = b.box;
                    outer.Inflate(.48, .48);
                    double r = b.track.RadiusX + .48;
                    d.DrawRoundedRectangle(null, new Pen(B("D6F1F9FF"), .8), outer, r, r);
                }
            }
        }

        CoreBar targetBar;
        System.Windows.Controls.Primitives.Popup hint;
        TextBlock tipLine, tipDetail, tipSecond, tipLoad, tipLoadSecond;
        DockPanel secondRow;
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
            bool pair = b.sibling != null;
            string lp = UiLanguage.Text("逻辑处理器 ", "Logical processor ");
            string first = lp + b.Id(b.info.lp);
            tipLine.Text = UiLanguage.Text("物理核心 ", "Physical core ") + b.Id(b.info.core) + "   ·   " + (pair ? b.Kind : first);
            tipDetail.Text = pair ? first : b.Kind;
            tipLoad.Text = BarLoad(b.index);
            secondRow.Visibility = pair ? Visibility.Visible : Visibility.Collapsed;
            if (pair)
            {
                tipSecond.Text = lp + b.Id(b.sibling.lp);
                tipLoadSecond.Text = BarLoad(b.index + 1);
            }
        }

        string BarLoad(int index)
        {
            double load = state.ProcessorLoad(index);
            return double.IsNaN(load) ? UiLanguage.Text("采样中", "Sampling…") : F(load, "0.0") + "%";
        }

        CoreBar BarAt(Point p)
        {
            if (p.X < 16 || p.X > 238 || p.Y < rowY || p.Y > rowY + barH) return null;
            // Share empty gutters between neighbours. Leave the P/E labels inactive.
            CoreBar hit = null;
            double nearest = double.MaxValue;
            foreach (var b in bars)
            {
                if (p.Y < b.box.Top - rowPadding || p.Y > b.box.Bottom + rowPadding) continue;
                if (p.X >= b.box.Left - b.labelWidth && p.X < b.box.Left) return null;
                double distance = Math.Abs(p.X - (b.box.Left + b.box.Width / 2));
                if (distance < nearest)
                {
                    nearest = distance;
                    hit = b;
                }
            }
            return hit;
        }

        void LocateBar(Point p)
        {
            CoreBar hit = quiet || inMenu ? null : BarAt(p);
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

        DockPanel TipRow(out TextBlock name, out TextBlock value)
        {
            var row = new DockPanel { Margin = new Thickness(0, 3, 0, 0) };
            name = new TextBlock { FontSize = 11, Foreground = B("AEDFFF") };
            value = new TextBlock { FontSize = 11, Foreground = B("AEDFFF"), TextAlignment = TextAlignment.Right,
                MinWidth = 42, Margin = new Thickness(12, 0, 0, 0) };
            DockPanel.SetDock(value, Dock.Right);
            row.Children.Add(value);
            row.Children.Add(name);
            return row;
        }

        void BindBars()
        {
            tipLine = new TextBlock
            {
                FontSize = 11,
                Foreground = B("E6EDF6"),
                FontWeight = FontWeights.SemiBold
            };
            var stack = new StackPanel();
            stack.Children.Add(tipLine);
            stack.Children.Add(TipRow(out tipDetail, out tipLoad));
            secondRow = TipRow(out tipSecond, out tipLoadSecond);
            stack.Children.Add(secondRow);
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
