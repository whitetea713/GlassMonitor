using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Globalization;
using System.Runtime.InteropServices;

namespace GlassMonitor
{
    internal partial class Glass : Window
    {
        void Home()
        {
            if (hw == IntPtr.Zero)
            {
                Rect r = SystemParameters.WorkArea;
                Left = r.Right - Width - 24;
                Top = r.Top + 24;
                return;
            }

            IntPtr primary = MonitorFromPoint(new XY(), 1);
            Bounds a = WorkBounds(primary);
            double scale = MonitorScale(primary);
            int x = a.right - (int)Math.Round(254 * scale) - (int)Math.Round(24 * scale);
            SetWindowPos(hw, IntPtr.Zero, x, a.top + (int)Math.Round(24 * scale), 0, 0, 1 | 4 | 16);
        }

        [DllImport("shcore.dll")]
        static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint x, out uint y);
        [DllImport("user32")]
        static extern uint GetDpiForWindow(IntPtr window);
        [DllImport("user32")]
        static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, VisitMonitor callback, IntPtr data);
        delegate bool VisitMonitor(IntPtr monitor, IntPtr dc, ref Bounds bounds, IntPtr state);
        static double MonitorScale(IntPtr mon)
        {
            uint x, y;
            return GetDpiForMonitor(mon, 0, out x, out y) == 0 && x > 0 ? x / 96.0 : 1;
        }

        static MonitorData Info(IntPtr mon)
        {
            var data = new MonitorData
            {
                size = Marshal.SizeOf(typeof(MonitorData))
            };
            if (!GetMonitorInfo(mon, ref data))
                throw new InvalidOperationException();
            return data;
        }

        bool dragging, refreshQueued, resetGlass;
        void RestoreScreen(bool final = false)
        {
            if (placement == null || placement.Length < 6)
                return;
            try
            {
                var fields = placement;
                if (final) placement = null;
                IntPtr monitor = IntPtr.Zero;
                EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate (IntPtr m, IntPtr dc, ref Bounds bounds, IntPtr state)
                {
                    if (Info(m).device != fields[3])
                        return true;
                    monitor = m;
                    return false;
                }, IntPtr.Zero);
                if (monitor == IntPtr.Zero)
                {
                    Home();
                    return;
                }

                double scale = MonitorScale(monitor);
                Bounds a = WorkBounds(monitor);
                double fx = double.Parse(fields[4], CultureInfo.InvariantCulture), fy = double.Parse(fields[5], CultureInfo.InvariantCulture);
                if (!(fx >= 0 && fx <= 1 && fy >= 0 && fy <= 1))
                    return;
                int w = (int)Math.Round(Width * scale), h = (int)Math.Round(Height * scale);
                int x = a.left + (int)Math.Round((a.right - a.left - w) * fx);
                int y = a.top + (int)Math.Round((a.bottom - a.top - h) * fy);
                // WPF applies the target DPI size when crossing monitors. Move only.
                SetWindowPos(hw, IntPtr.Zero, x, y, 0, 0, 1 | 4 | 16);
            }
            catch
            {
                Home();
            }
        }

        void RefreshDisplay()
        {
            if (refreshQueued)
                return;
            refreshQueued = true;
            Dispatcher.BeginInvoke(new Action(delegate
            {
                refreshQueued = false;
                if (!IsLoaded || hw == IntPtr.Zero)
                    return;
                HideBar();
                if (inMenu)
                    Dismiss();
                if (resetGlass)
                {
                    resetGlass = false;
                    fw = fh = 0;
                    ClearMenuGlass();
                }

                InvalidateMeasure();
                InvalidateVisual();
                if (!dragging)
                    KeepCard();
                SyncLayer();
            }), DispatcherPriority.Loaded);
        }

        static XY HintLocation(XY anchor, Bounds area, int top, int bottom, int width, int height, double scale)
        {
            int pad = (int)Math.Ceiling(8 * scale), gap = (int)Math.Ceiling(5 * scale);
            int y = top - gap - height;
            if (y < area.top + pad)
                y = bottom + gap;
            return new XY
            {
                x = Keep(anchor.x - width / 2, area.left, area.right, width, pad),
                y = Keep(y, area.top, area.bottom, height, pad)
            };
        }

        System.Windows.Controls.Primitives.CustomPopupPlacement[] PlaceHint(Size popup, Size target, Point offset)
        {
            Rect cell = hint.PlacementRectangle;
            var origin = PointToScreen(cell.TopLeft);
            var center = PointToScreen(new Point(cell.X + cell.Width / 2, cell.Y + cell.Height / 2));
            var end = PointToScreen(cell.BottomRight);
            XY at = new XY
            {
                x = (int)Math.Round(center.X),
                y = (int)Math.Round(center.Y)
            };
            var mon = MonitorFromPoint(at, 2);
            XY pos = HintLocation(at, WorkBounds(mon), (int)Math.Round(origin.Y), (int)Math.Round(end.Y), (int)Math.Round(popup.Width), (int)Math.Round(popup.Height), MonitorScale(mon));
            return new[]
            {
                new System.Windows.Controls.Primitives.CustomPopupPlacement(new Point(pos.x - origin.X, pos.y - origin.Y), System.Windows.Controls.Primitives.PopupPrimaryAxis.None)
            };
        }

        void Bottom()
        {
            // Lowering the owner also moves its fading popup behind other apps.
            if (menuTicking && !revealing) return;
            if (!Topmost) SetWindowPos(hw, new IntPtr(1), 0, 0, 0, 0, 19);
            SyncLayer();
        }

        Window layer;
        IntPtr pane;
        Backdrop frost;
        int fw, fh;
        [DllImport("user32")]
        static extern bool GetWindowRect(IntPtr h, [Out] int[] bounds);
        void InitLayer()
        {
            try
            {
                layer = new Window
                {
                    Title = "Glass Backdrop",
                    Topmost = this.Topmost,
                    WindowStyle = WindowStyle.None,
                    ResizeMode = ResizeMode.NoResize,
                    ShowActivated = false,
                    ShowInTaskbar = false,
                    Left = Left,
                    Top = Top,
                    Width = Width,
                    Height = Height,
                    AllowsTransparency = true,
                    Background = Brushes.Transparent
                };
                layer.SourceInitialized += delegate
                {
                    pane = new WindowInteropHelper(layer).Handle;
                    SetWindowLong(pane, -20, GetWindowLong(pane, -20) | 128 | 32 | 0x08000000);
                };
                layer.Show();
                frost = new Backdrop(pane, 1, 1, 0);
                SyncLayer();
            }
            catch
            {
                if (frost != null) frost.Dispose();
                if (layer != null)
                    layer.Close();
                pane = IntPtr.Zero;
                frost = null;
            }
        }

        void SyncLayer()
        {
            if (frost == null || pane == IntPtr.Zero)
                return;
            int[] r = new int[4];
            if (!GetWindowRect(hw, r))
                return;
            int w = r[2] - r[0], h = r[3] - r[1];
            if (w <= 4 || h <= 4 || WindowState == WindowState.Minimized)
            {
                frost.Fade(0);
                return;
            }

            double scale = GetDpiForWindow(hw) / 96.0;
            int inset = Math.Max(1, (int)Math.Round(scale * 1.5));
            if (fw != w || fh != h)
            {
                fw = w;
                fh = h;
                frost.Resize(w - 2 * inset, h - 2 * inset, (float)(22 * scale - inset));
            }

            frost.Fade(1f);
            SetWindowPos(pane, hw, r[0] + inset, r[1] + inset, w - 2 * inset, h - 2 * inset, 16 | 0x200);
        }

        [StructLayout(LayoutKind.Sequential)]
        struct XY
        {
            public int x, y;
        }

        [DllImport("user32")]
        static extern bool GetCursorPos(out XY pt);
        [DllImport("user32")]
        static extern bool SetForegroundWindow(IntPtr h);
        [StructLayout(LayoutKind.Sequential)]
        struct Bounds
        {
            public int left, top, right, bottom;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct MonitorData
        {
            public int size;
            public Bounds monitor, work;
            public uint flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string device;
        }

        [DllImport("user32")]
        static extern IntPtr MonitorFromPoint(XY point, uint flags);
        [DllImport("user32")]
        static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
        [DllImport("user32", CharSet = CharSet.Unicode)]
        static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorData info);
        static Bounds WorkBounds(IntPtr monitor)
        {
            var info = new MonitorData
            {
                size = Marshal.SizeOf(typeof(MonitorData))
            };
            if (GetMonitorInfo(monitor, ref info))
                return info.work;
            var r = SystemParameters.WorkArea;
            return new Bounds
            {
                left = (int)r.Left,
                top = (int)r.Top,
                right = (int)r.Right,
                bottom = (int)r.Bottom
            };
        }

        static int Keep(int value, int low, int high, int size, int pad)
        {
            int safe = Math.Min(pad, Math.Max(0, (high - low - size) / 2));
            return Math.Max(low + safe, Math.Min(value, high - size - safe));
        }

        void KeepCard()
        {
            if (dragging || hw == IntPtr.Zero || WindowState != WindowState.Normal || !IsLoaded)
                return;
            int[] r = new int[4];
            if (!GetWindowRect(hw, r))
                return;
            Bounds area = WorkBounds(MonitorFromWindow(hw, 2));
            int pad = (int)Math.Ceiling(8 * VisualTreeHelper.GetDpi(this).DpiScaleX);
            int x = Keep(r[0], area.left, area.right, r[2] - r[0], pad);
            int y = Keep(r[1], area.top, area.bottom, r[3] - r[1], pad);
            if (x != r[0] || y != r[1])
            {
                SetWindowPos(hw, IntPtr.Zero, x, y, 0, 0, 1 | 4 | 16);
                SyncLayer();
                if (placement == null) Save();
            }
        }

        IntPtr ScreenChange(IntPtr win, int msg, IntPtr wp, IntPtr lp, ref bool handled)
        {
            // Power source, automatic resume, and device-tree changes invalidate the snapshot.
            if (msg == 0x218 && wp.ToInt64() == 10) skipPoll = false;
            if ((msg == 0x218 && wp.ToInt64() == 18) ||
                (msg == 0x219 && wp.ToInt64() == 7))
            {
                skipPoll = false;
                passive.Reset();
            }
            if (msg == 0x7e || msg == 0x2e0 || (msg == 0x1a && wp.ToInt64() == 47))
            {
                passive.Reset();
                resetGlass = true;
                RefreshDisplay();
            }

            return IntPtr.Zero;
        }
    }
}
