using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace GlassMonitor
{
    internal partial class Glass
    {
        // The home page determines the popup footprint. The second page is
        // measured inside it once, so switching cannot flip popup placement.
        int pageId, frostHeight;
        bool forward, suppressRelease;
        double pageFrom, pageStart, returnAt, visibleHeight;
        Grid deck;
        Border homeSlide, detailSlide;
        ScrollViewer home, choices;
        Canvas sheet;
        DockPanel detail;
        Button back;
        Border rim;
        PageFrame frame;
        readonly TranslateTransform slideHome = new TranslateTransform(), slideDetail = new TranslateTransform();

        static ImageBrush PageBrush()
        {
            return new ImageBrush { ViewboxUnits = BrushMappingMode.Absolute, ViewportUnits = BrushMappingMode.Absolute };
        }

        sealed class PageFrame : FrameworkElement
        {
            readonly Border rim;
            readonly Pen pen;
            readonly ImageBrush top = PageBrush(), bottom = PageBrush();
            readonly RectangleGeometry edge = new RectangleGeometry();
            public ImageSource Shadow
            {
                get { return top.ImageSource; }
                set { top.ImageSource = bottom.ImageSource = value; }
            }

            public PageFrame(Border source)
            {
                rim = source;
                pen = new Pen(rim.BorderBrush, rim.BorderThickness.Left);
                edge.RadiusX = edge.RadiusY = rim.CornerRadius.TopLeft;
            }

            public void HeightCut(double cut, double scale)
            {
                // Keep the original top and bottom shadow pixels. Only move the
                // lower half; no layout, blur effects or new surfaces per frame.
                double h = Math.Max(0, ActualHeight - cut);
                double mid = Math.Round(h * scale / 2) / scale;
                top.Viewbox = top.Viewport = new Rect(0, 0, ActualWidth, mid);
                bottom.Viewbox = new Rect(0, mid + cut, ActualWidth, h - mid);
                bottom.Viewport = new Rect(0, mid, ActualWidth, h - mid);
                var pos = VisualTreeHelper.GetOffset(rim);
                double inset = pen.Thickness / 2;
                edge.Rect = new Rect(pos.X + inset, pos.Y + inset,
                    Math.Max(0, rim.ActualWidth - pen.Thickness), Math.Max(0, rim.ActualHeight - pen.Thickness - cut));
            }

            protected override void OnRender(DrawingContext dc)
            {
                var size = new Rect(RenderSize);
                dc.DrawRectangle(top, null, size);
                dc.DrawRectangle(bottom, null, size);
                dc.DrawGeometry(rim.Background, pen, edge);
            }
        }

        void BindPages()
        {
            Option(4).Click += delegate { EnterPage(4); };
            Option(6).Click += delegate { EnterPage(6); };
            controls.PreviewKeyDown += PageKey;
            controls.PreviewMouseDown += delegate(object sender, MouseButtonEventArgs e)
            {
                if (pageId != 0 && e.GetPosition(controls).Y > visibleHeight)
                {
                    e.Handled = true;
                    Dismiss();
                    return;
                }
                if (e.ChangedButton != MouseButton.Left) return;
                suppressRelease = PageLocked;
                if (suppressRelease) e.Handled = true;
                else if (controls.IsMouseOver) FinishMenuEntrance();
            };
            controls.PreviewMouseUp += delegate(object sender, MouseButtonEventArgs e)
            {
                if (e.ChangedButton != MouseButton.Left) return;
                if (suppressRelease || PageLocked) e.Handled = true;
                suppressRelease = false;
            };
        }

        bool PageLocked { get { return pageId != 0 && (!sheet.IsHitTestVisible || returnAt > 0); } }

        void EnterPage(int id)
        {
            if (!inMenu || !controls.IsOpen || pageId != 0) return;
            FinishMenuEntrance();
            var content = (Grid)controls.Template.FindName("deck", controls);
            if (deck != content)
            {
                deck = content;
                home = (ScrollViewer)controls.Template.FindName("home", controls);
                sheet = (Canvas)controls.Template.FindName("sheet", controls);
                detail = (DockPanel)controls.Template.FindName("detail", controls);
                choices = (ScrollViewer)controls.Template.FindName("choices", controls);
                back = (Button)controls.Template.FindName("back", controls);
                back.Tag = Geometry.Parse("M11,3 L5,9 L11,15");
                back.Click += delegate { LeavePage(); };
                rim = (Border)controls.Template.FindName("rim", controls);
                frame = new PageFrame(rim);
                ((Grid)controls.Template.FindName("surface", controls)).Children.Add(frame);
                var slides = (Grid)controls.Template.FindName("slides", controls);
                homeSlide = (Border)slides.Children[0];
                detailSlide = (Border)slides.Children[1];
            }
            pageId = id;
            forward = true;
            pageFrom = returnAt = 0;
            sheet.Visibility = frame.Visibility = Visibility.Visible;
            rim.Opacity = menuShadow.Opacity = 0;
            home.IsHitTestVisible = sheet.IsHitTestVisible = false;
            choices.Content = id == 4 ? gpuChoices : languageChoices;
            choices.ScrollToTop();
            RefreshPage();
            controls.Focus();
            if (!PrepareSlides()) pageFrom = 1;
            pageStart = MotionTime;
            PaintMenu(pageStart);
        }

        void RefreshPage()
        {
            if (pageId == 0) return;
            back.Content = pageId == 4 ? UiLanguage.Text("选择 GPU", "Select GPU") : UiLanguage.Text("语言", "Language");
            controls.UpdateLayout();
            detail.Width = deck.ActualWidth;
            detail.MaxHeight = deck.ActualHeight;
            controls.UpdateLayout();
            var dpi = VisualTreeHelper.GetDpi(controls);
            try
            {
                menuShadow.Opacity = 1;
                EnsureShadow((int)Math.Round(menuPlate.ActualWidth * dpi.DpiScaleX),
                    (int)Math.Round(menuPlate.ActualHeight * dpi.DpiScaleY), dpi);
                frame.Shadow = shadowBrush.ImageSource;
            }
            catch (Exception e) { System.Diagnostics.Trace.WriteLine(e.Message); }
            finally { menuShadow.Opacity = 0; }
            if (pageStart > 0) PaintMenu(MotionTime);
        }

        // Rasterize each page only once per direction. Opacity on live
        // scrolling panels would allocate off-screen targets at every clip size.
        bool PrepareSlides(bool returning = false)
        {
            if (!MenuEffects) return false;
            if (homeSlide.Background != null) return true;
            try
            {
                if (returning) Option(pageId).Focus();
                home.Opacity = sheet.Opacity = 1;
                controls.UpdateLayout();
                var dpi = VisualTreeHelper.GetDpi(controls);
                int w = (int)Math.Round(deck.ActualWidth * dpi.DpiScaleX);
                int h = (int)Math.Round(deck.ActualHeight * dpi.DpiScaleY);
                var first = PageBrush();
                var second = PageBrush();
                first.ImageSource = Raster(home, w, h, dpi);
                second.ImageSource = Raster(sheet, w, h, dpi);
                first.Transform = slideHome;
                second.Transform = slideDetail;
                homeSlide.Opacity = detailSlide.Opacity = 1;
                homeSlide.Background = first;
                detailSlide.Background = second;
                home.Opacity = sheet.Opacity = 0;
                return true;
            }
            catch (Exception e)
            {
                System.Diagnostics.Trace.WriteLine(e.Message);
                ReleaseSlides();
                return false;
            }
        }

        void ReleaseSlides()
        {
            // Border can retain its old drawing until the next layout pass.
            homeSlide.Opacity = detailSlide.Opacity = 0;
            homeSlide.Background = detailSlide.Background = null;
            sheet.Opacity = 1;
            home.Opacity = 0;
        }

        void PageSelected(int id)
        {
            if (pageId != id || !forward || returnAt != 0) return;
            if (!MenuEffects) { LeavePage(); return; }
            returnAt = MotionTime + .105;
            SetMenuClock(true);
        }

        double PageProgress(double now)
        {
            return UnitRange(pageFrom + (now - pageStart) / (forward ? .210 : -.210));
        }

        void LeavePage()
        {
            if (pageId == 0 || !forward) return;
            if (Mouse.LeftButton == MouseButtonState.Pressed) suppressRelease = true;
            double now = MotionTime;
            pageFrom = PrepareSlides(true) ? PageProgress(now) : 0;
            pageStart = MotionTime;
            forward = false;
            returnAt = 0;
            sheet.IsHitTestVisible = false;
            PaintMenu(pageStart);
        }

        // Both horizontal movement and frame height use CSS timing curves.
        static double EasePage(double x, double x1, double y1, double x2, double y2)
        {
            if (x == 0 || x == 1) return x;
            double a = 0, b = 1, t = 0;
            for (int i = 0; i < 16; i++)
            {
                t = (a + b) * .5;
                double v = 1 - t;
                if (3 * v * t * (v * x1 + t * x2) + t * t * t < x) a = t;
                else b = t;
            }
            return 3 * (1 - t) * t * ((1 - t) * y1 + t * y2) + t * t * t;
        }

        bool PaintPage(double now, bool effects)
        {
            if (returnAt > 0 && (!effects || now >= returnAt))
            {
                pageFrom = PrepareSlides(true) ? 1 : 0;
                pageStart = now = MotionTime;
                forward = false;
                returnAt = 0;
                sheet.IsHitTestVisible = false;
            }
            double p = effects ? PageProgress(now) : forward ? 1 : 0;
            var dpi = VisualTreeHelper.GetDpi(controls);
            double dy = Math.Max(0, deck.ActualHeight - detail.ActualHeight);
            double fraction = forward ? EasePage(p, .22, .61, .34, 1) :
                pageFrom <= 0 ? 0 : EasePage(pageFrom, .22, .61, .34, 1) *
                (1 - EasePage(1 - p / pageFrom, .22, .61, .34, 1));
            double cut = Math.Round(dy * fraction * dpi.DpiScaleY);
            if (menuFrost != null)
            {
                try { menuFrost.SetHeight((float)Math.Max(1, frostHeight - cut)); }
                catch (Exception error)
                {
                    System.Diagnostics.Trace.WriteLine(error.Message);
                    menuFrost.Dispose();
                    menuFrost = null;
                }
            }
            if (!forward && p <= 0)
            {
                var entry = Option(pageId);
                ResetPage();
                if (!entry.IsVisible) entry = Option(0);
                entry.Focus();
                return false;
            }
            if (homeSlide.Background != null)
            {
                // Equal source and destination rectangles crop the two fixed
                // textures without creating a differently sized clip layer.
                var view = new Rect(0, 0, deck.ActualWidth, Math.Max(0, deck.ActualHeight - cut / dpi.DpiScaleY));
                var first = (ImageBrush)homeSlide.Background;
                var second = (ImageBrush)detailSlide.Background;
                first.Viewbox = first.Viewport = second.Viewbox = second.Viewport = view;
                double x = deck.ActualWidth * EasePage(p, .42, 0, .58, 1);
                slideHome.X = -x;
                slideDetail.X = deck.ActualWidth - x;
                homeSlide.Background.Opacity = 1 - .6 * p;
                detailSlide.Background.Opacity = forward ? Smooth(UnitRange(p * .210 / .160)) :
                    Smooth(UnitRange(pageFrom * .210 / .160)) * (1 - Smooth(UnitRange((pageFrom - p) * .210 / .160)));
            }
            cut /= dpi.DpiScaleY;
            visibleHeight = menuPlate.ActualHeight - cut;
            frame.HeightCut(cut, dpi.DpiScaleY);
            if (forward && p == 1)
            {
                ReleaseSlides();
                sheet.IsHitTestVisible = true;
                return returnAt > 0;
            }
            return true;
        }

        void ResetPage()
        {
            if (pageId == 0) return;
            pageId = 0;
            pageStart = returnAt = 0;
            frame.Shadow = null;
            choices.Content = null;
            sheet.Visibility = frame.Visibility = Visibility.Collapsed;
            ReleaseSlides();
            home.IsHitTestVisible = true;
            rim.Opacity = home.Opacity = 1;
            if (menuShadow != null) menuShadow.Opacity = 1;
        }

        void PageKey(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.System) return;
            if (e.Key == Key.Escape || (pageId != 0 && e.Key == Key.Left))
            {
                e.Handled = true;
                if (e.IsRepeat) return;
                if (pageId != 0 && forward) LeavePage();
                else if (e.Key == Key.Escape) Dismiss();
                return;
            }
            if (e.Key == Key.Enter && e.IsRepeat) { e.Handled = true; return; }
            FinishMenuEntrance();
            if (pageId == 0)
            {
                if (e.Key == Key.Right || e.Key == Key.Enter)
                    foreach (int id in new[] { 4, 6 })
                        if (Option(id).IsKeyboardFocusWithin)
                        {
                            e.Handled = true;
                            EnterPage(id);
                            break;
                        }
                return;
            }
            e.Handled = true;
            if (!forward || returnAt > 0) return;
            if (!sheet.IsHitTestVisible)
            {
                pageFrom = 1;
                PaintMenu(MotionTime);
            }
            var currentButton = Keyboard.FocusedElement as Button;
            var rows = (StackPanel)choices.Content;
            int index = currentButton == null ? -1 : rows.Children.IndexOf(currentButton);
            if (e.Key == Key.Enter || e.Key == Key.Space)
            {
                if (!e.IsRepeat && (currentButton == back || index >= 0))
                    currentButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                return;
            }
            int dir = e.Key == Key.Up || (e.Key == Key.Tab && (Keyboard.Modifiers & ModifierKeys.Shift) != 0) ? -1 : 1;
            if (e.Key == Key.Home) index = -1;
            else if (e.Key == Key.End) index = rows.Children.Count - 1;
            else if (e.Key == Key.Down || e.Key == Key.Up || e.Key == Key.Tab)
            {
                do
                {
                    index += dir;
                    if (index < -1) index = rows.Children.Count - 1;
                    if (index == rows.Children.Count) index = -1;
                } while (index >= 0 && !(rows.Children[index] is Button));
            }
            else return;
            var next = index < 0 ? back : (Button)rows.Children[index];
            next.Focus();
            next.BringIntoView();
        }
    }
}
