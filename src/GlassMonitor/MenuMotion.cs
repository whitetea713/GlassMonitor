using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace GlassMonitor
{
    internal partial class Glass
    {
        // Only subscribed during a transition. The sample and plot clocks never
        // drive the menu. A reversal travels just the remaining distance.
        readonly ScaleTransform menuZoom = new ScaleTransform();
        MenuSwitch[] menuSwitches;
        readonly ImageBrush shadowBrush = new ImageBrush { Opacity = 0 };
        Grid menuPlate, menuShadow;
        Border menuPlane;
        bool menuTicking, revealing;
        double menuFrom, menuStart, reopenAt;

        static bool MenuEffects
        {
            get { return SystemParameters.ClientAreaAnimation && SystemParameters.MenuAnimation; }
        }

        static double UnitRange(double t) { return Math.Min(1, Math.Max(0, t)); }
        static double Smooth(double t) { return t * t * (3 - 2 * t); }
        static double MenuSize(double p) { return .92 + .08 * (1 - Math.Pow(1 - p, 2.1)); }
        static double MenuAlpha(double p) { return Smooth(UnitRange(p / .84)); }

        double MenuProgress(double now)
        {
            return UnitRange(menuFrom + Math.Max(0, now - menuStart) / (revealing ? .200 : -.160));
        }

        // Position relative to the painted border, excluding the shadow margin.
        static Point MenuPivot(double width, double height, double clickX, double clickY)
        {
            double w = width - 18, h = height - 18;
            double x = (clickX - 9) / w, y = (clickY - 7) / h;
            // Horizontal placement is primary. Only use a vertical hinge when
            // clamped into the middle of a narrow display.
            if (x > .25 && x < .75 && (y < .25 || y > .75))
                return new Point(9 + w * .5, 7 + h * (y < .5 ? .05 : .95));
            return new Point(9 + w * (x < .5 ? .05 : .95), 7 + h * .5);
        }

        void PrepareMenuOpen()
        {
            // Capture before measuring/positioning a replacement popup.
            suppressRelease = false;
            reopenAt = menuTicking && !revealing ? MenuProgress(MotionTime) : 0;
            SetMenuClock(false);
            // A fast reopen can reuse the popup before WPF destroys its HWND.
            controls.Opacity = 0;
            ReleaseMenuPlane();
            var popup = controls.Parent as Popup;
            if (popup != null) popup.PopupAnimation = PopupAnimation.None;
            menuZoom.ScaleX = menuZoom.ScaleY = 1;
        }

        static RenderTargetBitmap Raster(Visual visual, int width, int height, DpiScale dpi)
        {
            var bitmap = new RenderTargetBitmap(width, height, dpi.PixelsPerInchX,
                dpi.PixelsPerInchY, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            bitmap.Freeze();
            return bitmap;
        }

        void EnsureShadow(int width, int height, DpiScale dpi)
        {
            var shadow = shadowBrush.ImageSource as BitmapSource;
            if (shadow == null || shadow.PixelWidth != width || shadow.PixelHeight != height ||
                shadow.DpiX != dpi.PixelsPerInchX || shadow.DpiY != dpi.PixelsPerInchY)
                shadowBrush.ImageSource = Raster(menuShadow, width, height, dpi);
        }

        // Capture only our own menu, at the final device pixel size. No text
        // hinting or pixel snapping is repeated at intermediate scales.
        ImageBrush CaptureMenu(Visual surface)
        {
            if (menuShadow == null || menuPlate == null) return null;
            double shadowOpacity = menuShadow.Opacity;
            try
            {
                var dpi = VisualTreeHelper.GetDpi(surface);
                int width = (int)Math.Round(menuPlate.ActualWidth * dpi.DpiScaleX);
                int height = (int)Math.Round(menuPlate.ActualHeight * dpi.DpiScaleY);
                if (width < 1 || height < 1) return null;
                if (pageId != 0)
                    return new ImageBrush(Raster(menuPlate, width, height, dpi)) { Transform = menuZoom };
                // Blurring the fixed shadow in software is the expensive part.
                // Reuse just that decoration at the same size and DPI. The live
                // popup always uses its original effect, even after a resize.
                EnsureShadow(width, height, dpi);
                menuShadow.Opacity = 0;
                shadowBrush.Opacity = 1;
                return new ImageBrush(Raster(menuPlate, width, height, dpi)) { Transform = menuZoom };
            }
            catch (Exception e)
            {
                System.Diagnostics.Trace.WriteLine(e.Message);
                return null;
            }
            finally
            {
                shadowBrush.Opacity = 0;
                menuShadow.Opacity = shadowOpacity;
            }
        }

        void OpenMenuMotion()
        {
            revealing = true;
            menuPlate = controls.Template.FindName("plate", controls) as Grid;
            menuShadow = controls.Template.FindName("shadow", controls) as Grid;
            menuPlane = controls.Template.FindName("plane", controls) as Border;
            bool effects = MenuEffects;
            // The MenuBase class handler may close the popup before our outside
            // click handler runs. Arm retention as soon as opening has finished.
            var popup = controls.Parent as Popup;
            if (effects && popup != null && popup.AllowsTransparency)
                popup.PopupAnimation = PopupAnimation.Fade;
            double now = MotionTime;
            foreach (var toggle in menuSwitches)
            {
                toggle.Attach(reopenAt > 0);
                toggle.Paint(now, effects);
            }
            menuFrom = 1;
            if (menuPlate != null) menuPlate.Background = shadowBrush;
            if (effects && menuPlate != null && menuPlane != null)
            {
                menuPlate.RenderTransform = menuZoom;
                menuPlate.UpdateLayout();
                menuPlane.Background = CaptureMenu(controls);
                if (menuPlane.Background != null)
                {
                    // Keep input on the real items in the same popup, including
                    // their scaled hit boxes. Only the single bitmap is visible.
                    menuPlane.Opacity = 1;
                    menuPlate.Opacity = 0;
                    menuFrom = reopenAt;
                }
            }
            menuStart = MotionTime;
            PaintMenu(menuStart);
            controls.Opacity = 1;
        }

        void FinishMenuEntrance()
        {
            if (!revealing || menuPlane == null || menuPlane.Background == null) return;
            menuFrom = 1;
            PaintMenu(MotionTime);
        }

        void ReleaseMenuPlane()
        {
            if (menuPlane == null || menuPlane.Background == null) return;
            // Hide first. WPF can defer clearing a Border's drawing until layout.
            menuPlane.Opacity = 0;
            menuPlane.Background = null;
            menuPlate.Opacity = 1;
        }

        // Let WPF retire the original popup as a click-through window. Hiding
        // it first and painting a second HWND can expose a blank desktop frame.
        UIElement PrepareMenuExit()
        {
            if (!revealing || !MenuEffects || menuPlane == null) return null;
            var popup = controls.Parent as Popup;
            var source = PresentationSource.FromVisual(controls);
            var root = source == null ? null : source.RootVisual as UIElement;
            if (popup == null || popup.PopupAnimation != PopupAnimation.Fade || root == null) return null;

            if (menuPlane.Background == null)
            {
                menuPlane.Background = CaptureMenu(controls);
                if (menuPlane.Background == null) return null;
                menuPlane.Opacity = 1;
                menuPlate.Opacity = 0;
            }
            return root;
        }

        void CloseMenuMotion(UIElement root)
        {
            if (root == null || !root.IsVisible || menuPlane == null || menuPlane.Background == null)
            {
                StopMenuMotion();
                return;
            }

            // IsOpen=false has released the popup's input. Only one fade should
            // drive the pixels, using the same progress as the glass and scale.
            root.BeginAnimation(OpacityProperty, null);
            double now = MotionTime;
            menuFrom = MenuProgress(now);
            menuStart = now;
            revealing = false;
            PaintMenu(now);
        }

        void SetMenuClock(bool active)
        {
            if (active == menuTicking) return;
            menuTicking = active;
            if (active) CompositionTarget.Rendering += MenuFrame;
            else CompositionTarget.Rendering -= MenuFrame;
        }

        void StopMenuMotion()
        {
            bool wasClosing = menuTicking && !revealing;
            SetMenuClock(false);
            if (controls != null && !controls.IsOpen) controls.Opacity = 0;
            ReleaseMenuPlane();
            menuPlane = null;
            menuShadow = null;
            menuPlate = null;
            menuFrom = 0;
            revealing = false;
            if (menuLayer != null) menuLayer.Hide();
            if (wasClosing && IsLoaded && !inMenu) Bottom();
        }

        void MenuFrame(object sender, EventArgs args)
        {
            if (menuTicking) PaintMenu(MotionTime);
        }

        void PaintMenu(double now)
        {
            bool effects = MenuEffects;
            double p = effects ? MenuProgress(now) : revealing ? 1 : 0;
            if (!revealing && p <= 0)
            {
                StopMenuMotion();
                return;
            }
            double zoom = MenuSize(p), alpha = MenuAlpha(p);
            menuZoom.ScaleX = menuZoom.ScaleY = zoom;
            if (revealing && p == 1)
            {
                if (!effects) menuFrom = 1;
                ReleaseMenuPlane();
            }
            else menuPlane.Background.Opacity = alpha;
            if (menuFrost != null)
            {
                try { menuFrost.Transform((float)zoom, (float)alpha); }
                catch (Exception e)
                {
                    System.Diagnostics.Trace.WriteLine(e.Message);
                    menuFrost.Dispose();
                    menuFrost = null;
                }
            }
            bool active = !revealing || p < 1;
            if (revealing && pageId != 0) active |= PaintPage(now, effects);
            if (revealing)
                foreach (var toggle in menuSwitches) active |= toggle.Paint(now, effects);
            SetMenuClock(active);
        }

        sealed class MenuSwitch
        {
            readonly MenuItem item;
            readonly SolidColorBrush track = new SolidColorBrush(), thumb = new SolidColorBrush();
            readonly MatrixTransform shift = new MatrixTransform();
            double from, to, start, last = double.NaN;

            public MenuSwitch(Glass owner, int index)
            {
                item = owner.Option(index);
                RoutedEventHandler change = delegate(object sender, RoutedEventArgs args)
                {
                    if (!owner.revealing || !owner.controls.IsOpen || args.OriginalSource != item) return;
                    owner.FinishMenuEntrance();
                    double now = MotionTime;
                    from = Value(now);
                    to = item.IsChecked ? 1 : 0;
                    start = now;
                    if (Paint(now, MenuEffects)) owner.SetMenuClock(true);
                };
                item.Checked += change;
                item.Unchecked += change;
            }

            public void Attach(bool resume)
            {
                item.ApplyTemplate();
                var rail = (Border)item.Template.FindName("track", item);
                var knob = (Ellipse)item.Template.FindName("knob", item);
                rail.Background = track;
                knob.Fill = thumb;
                knob.RenderTransform = shift;
                double target = item.IsChecked ? 1 : 0;
                if (!resume || to != target) from = to = target;
            }

            double Value(double now)
            {
                double u = UnitRange((now - start) / .225);
                return from + (to - from) * Smooth(1 - Math.Pow(1 - u, 1.55));
            }

            static Color Mix(Color a, Color b, double t)
            {
                return Color.FromArgb((byte)Math.Round(a.A + (b.A - a.A) * t),
                    (byte)Math.Round(a.R + (b.R - a.R) * t), (byte)Math.Round(a.G + (b.G - a.G) * t),
                    (byte)Math.Round(a.B + (b.B - a.B) * t));
            }

            public bool Paint(double now, bool effects)
            {
                double q = effects && from != to ? Value(now) : to;
                if (q == to) from = to;
                if (q == last) return from != to;
                last = q;
                double stretch = q == 1 ? 0 : 2.4 * Math.Sin(Math.PI * q);
                shift.Matrix = new Matrix(1 + stretch / 11, 0, 0, 1, (11 - stretch) * q, 0);
                track.Color = Mix(Color.FromArgb(0x4a, 0xbb, 0xc9, 0xda), Color.FromRgb(0x86, 0xd4, 0xfa), q);
                thumb.Color = Mix(Color.FromRgb(0xf2, 0xfa, 0xff), Color.FromRgb(0x15, 0x2a, 0x3c), q);
                return from != to;
            }
        }
    }
}
