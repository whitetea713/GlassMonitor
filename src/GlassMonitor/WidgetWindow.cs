using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using System.Threading;
using System.IO;

namespace GlassMonitor
{
    internal partial class Glass : Window
    {
        [DllImport("user32")]
        static extern bool SetWindowPos(IntPtr w, IntPtr after, int x, int y, int cx, int cy, int flags);
        [DllImport("user32")]
        static extern int GetWindowLong(IntPtr w, int n);
        [DllImport("user32")]
        static extern int SetWindowLong(IntPtr w, int n, int v);
        IntPtr hw;
        readonly WidgetState state = new WidgetState();
        const double RestOpacity = .65;
        bool locked;
        public Glass()
        {
            Title = "Glass Monitor";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ShowActivated = false;
            Width = 254;
            Height = 180;
            Opacity = RestOpacity;
            Home();
            UiLanguage.Load(pref);
            bool multipleGroups;
            var processors = CpuTopology.Inventory(out multipleGroups);
            system = new SystemCollector(multipleGroups);
            PrepareBars(processors, multipleGroups);
            BindBars();
            LoadSettings();
            enhanced = EnhancedClient.Open(ModePreference());
            string[] roots = Array.ConvertAll(processors, processor => processor.Root());
            ThreadPool.QueueUserWorkItem(delegate { system.Initialize(roots); });
            PollAdapters();
            MouseEnter += delegate
            {
                ResumeHover();
                Tone();
            };
            MouseLeave += delegate
            {
                hover = false;
                Tone();
            };
            MouseRightButtonUp += delegate (object sender, System.Windows.Input.MouseButtonEventArgs e)
            {
                e.Handled = true;
                ShowMenu((System.Windows.Input.Keyboard.Modifiers & System.Windows.Input.ModifierKeys.Shift) != 0);
            };
            MouseLeftButtonDown += delegate (object sender, System.Windows.Input.MouseButtonEventArgs e)
            {
                if (inMenu)
                {
                    e.Handled = true;
                    Dismiss();
                    return;
                }

                if (quiet && DateTime.UtcNow.Ticks - closedAt < 1200000)
                {
                    e.Handled = true;
                    return;
                }

                quiet = false;
                Tone();
                if (!locked)
                {
                    placement = null;
                    dragging = true;
                    try
                    {
                        DragMove();
                    }
                    catch
                    {
                    }
                    finally
                    {
                        dragging = false;
                    }

                    KeepCard();
                    SavePosition();
                    RefreshDisplay();
                }

                Bottom();
            };
            SourceInitialized += delegate
            {
                hw = new WindowInteropHelper(this).Handle;
                HwndSource.FromHwnd(hw).AddHook(ScreenChange);
                SetWindowLong(hw, -20, GetWindowLong(hw, -20) | 128 | 0x08000000);
                Bottom();
            };
            DispatcherTimer timer = new DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(1)
            };
            DpiChanged += delegate
            {
                resetGlass = true;
                RefreshDisplay();
            };
            SizeChanged += delegate
            {
                SyncLayer();
            };
            Loaded += delegate
            {
                RestoreScreen();
                KeepCard();
                if (!File.Exists(pref))
                    Save();
                InitLayer();
                Read();
                Bottom();
                timer.Start();
            };
            LocationChanged += delegate
            {
                SyncLayer();
            };
            StateChanged += delegate
            {
                SyncLayer();
            };
            IsVisibleChanged += delegate
            {
                if (!IsVisible) UpdateMotion(false);
            };
            Closed += delegate
            {
                timer.Stop();
                StopMotion();
                if (enhanced != null) enhanced.Dispose();
                CloseGpu();
                system.Dispose();
                ClearMenuGlass();
                if (frost != null) frost.Dispose();
                if (pane != IntPtr.Zero)
                {
                    pane = IntPtr.Zero;
                    layer.Close();
                }
            };
            timer.Tick += delegate
            {
                if (WindowState == WindowState.Minimized)
                {
                    WindowState = WindowState.Normal;
                    Bottom();
                }

                Read();
            };
        }

        SensorSnapshot CollectEnhanced()
        {
            SensorSnapshot frame = null;
            if (enhanced != null)
            {
                frame = enhanced.Collect(DateTime.UtcNow);
                if (link != frame.State && (frame.State != LinkState.Ready || link != LinkState.Initializing))
                    Diagnostics.Fault("link " + link + " -> " + frame.State);
                link = frame.State;
                if (inMenu) UpdateMode();
            }
            return frame;
        }

        void Read()
        {
            DateTime utc = DateTime.UtcNow;
            var sample = system.Collect(utc);
            var frame = CollectEnhanced();
            ApplySnapshot(new MonitorSnapshot(sample, current, frame, DateTime.UtcNow),
                IsVisible && SystemParameters.ClientAreaAnimation);
            PollAdapters();
            // The menu freezes hover transitions, not the telemetry.
            if (inMenu) InvalidateVisual();
            else Tone();
        }

        // This path also accepts recorded snapshots without polling any device.
        void ApplySnapshot(MonitorSnapshot snapshot, bool animate)
        {
            state.Apply(snapshot);
            BarText();
            Fit();
            UpdateMotion(animate, true);
        }

        [DllImport("user32")]
        static extern IntPtr GetForegroundWindow();
        [DllImport("user32", CharSet = CharSet.Unicode)]
        static extern int GetClassName(IntPtr w, System.Text.StringBuilder s, int n);
        [DllImport("user32")]
        static extern IntPtr GetWindow(IntPtr w, int flag);
        bool desktop, hover;
        EnhancedClient enhanced;
        LinkState link = LinkState.Initializing;

        bool? ModePreference()
        {
            try
            {
                if (!File.Exists(pref + ".mode")) return null;
                return File.ReadAllText(pref + ".mode").Trim() == "enhanced";
            }
            catch (Exception) { return false; }
        }

        void SetEnhanced(bool enable)
        {
            if (enable == (enhanced != null)) return;
            var next = enable ? EnhancedClient.Open(true) : null;
            if (enable && next == null)
            {
                LocalizedDialog.Show(UiLanguage.Text("增强组件暂时不可用，仍在使用基础模式。", "Enhanced Sensors is unavailable. Basic mode is still active."));
                return;
            }
            try { WriteSetting(pref + ".mode", enable ? "enhanced" : "basic"); }
            catch (Exception e)
            {
                if (next != null) next.Dispose();
                LocalizedDialog.Show(UiLanguage.Error(UiLanguage.Text("无法保存采集模式。", "Could not save the sensor mode."), e));
                return;
            }
            if (enhanced != null) enhanced.Dispose();
            enhanced = next;
            link = LinkState.Initializing;
            if (enhanced != null)
                enhanced.SelectGpu(current == null ? -1 : current.VoltageKey);
            var frame = CollectEnhanced();
            state.RefreshSensors(current, frame, DateTime.UtcNow);
            Fit();
            UpdateMotion(IsVisible && SystemParameters.ClientAreaAnimation);
            InvalidateVisual();
        }

        [DllImport("user32")]
        static extern IntPtr WindowFromPoint(XY pt);
        void Tone()
        {
            if (inMenu)
                return;
            XY p;
            hover = !quiet && GetCursorPos(out p) && WindowFromPoint(p) == hw;
            if (!hover && targetBar != null)
                HideBar();
            if (Topmost)
            {
                Transition();
                InvalidateVisual();
                return;
            }
            var s = new System.Text.StringBuilder(100);
            IntPtr w = GetForegroundWindow();
            GetClassName(w, s, 100);
            bool active = s.ToString() == "WorkerW" || s.ToString() == "Progman";
            if (active && !desktop && w != hw && GetWindow(w, 3) == hw)
                SetWindowPos(hw, GetWindow(w, 2), 0, 0, 0, 0, 19);
            if (!active && desktop)
                Bottom();
            if (active != desktop && active)
                SyncLayer();
            desktop = active;
            Transition();
            InvalidateVisual();
        }

        static readonly DependencyProperty TintProperty = DependencyProperty.Register("Tint", typeof(double), typeof(Glass), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
        double Tint
        {
            get
            {
                return (double)GetValue(TintProperty);
            }
        }

        bool lastHover;
        void Transition()
        {
            if (hover == lastHover)
                return;
            lastHover = hover;
            var duration = TimeSpan.FromMilliseconds(SystemParameters.ClientAreaAnimation ? (hover ? 145 : 225) : 0);
            var curve = new System.Windows.Media.Animation.CubicEase
            {
                EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut
            };
            BeginAnimation(TintProperty, new System.Windows.Media.Animation.DoubleAnimation(hover ? 1 : 0, duration) { EasingFunction = curve });
            BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(hover ? 1 : RestOpacity, duration) { EasingFunction = curve });
        }

        string Accent(string vivid, string mono = "F3F7FC")
        {
            if (Tint == 0)
                return mono;
            if (Tint == 1)
                return vivid;
            Color a = C(mono), b = C(vivid);
            double f = Tint;
            return string.Format("{0:X2}{1:X2}{2:X2}", (byte)(a.R + (b.R - a.R) * f), (byte)(a.G + (b.G - a.G) * f), (byte)(a.B + (b.B - a.B) * f));
        }
    }
}
