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
        double[] cpu = new double[60], graphics = new double[60];
        double ram, ramMax, vram, vramMax;
        string temp = "", power = "";
        int samples;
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
            Opacity = .61;
            Home();
            UiLanguage.Load(pref);
            bars = Inventory();
            PlaceBars();
            BindBars();
            LoadSettings();
            enhanced = EnhancedClient.Open(ModePreference());
            cpu[59] = graphics[59] = -1;
            string[] roots = Array.ConvertAll(bars, bar => bar.Root());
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
            Closed += delegate
            {
                timer.Stop();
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
                var now = DateTime.UtcNow;
                frame = enhanced.Collect(now);
                now = DateTime.UtcNow;
                if (link != frame.State && (frame.State != LinkState.Ready || link != LinkState.Initializing))
                    Diagnostics.Fault("link " + link + " -> " + frame.State);
                link = frame.State;
                if (inMenu) UpdateMode();
                cpuT = F(EnhancedValue(frame, Metric.CpuTemperature, Unit.Celsius, now), "0");
                cpuW = F(EnhancedValue(frame, Metric.CpuPower, Unit.Watts, now), "0");
                cpuVoltage = EnhancedValue(frame, Metric.CpuVoltage, Unit.Volts, now);
                if (double.IsNaN(cpuVoltage))
                    cpuVoltage = BoardSlots.Voltage(frame, Metric.CpuVoltage, -1, now);
            }
            return frame;
        }

        void Read()
        {
            DateTime utc = DateTime.UtcNow;
            var sample = system.Collect(utc);
            var frame = CollectEnhanced();
            Array.Copy(cpu, 1, cpu, 0, 59);
            Array.Copy(graphics, 1, graphics, 0, 59);
            cpu[59] = sample.Cpu.Valid ? sample.Cpu.Value : -1;
            ramMax = sample.MemoryTotal.Valid ? sample.MemoryTotal.Value : 0;
            ram = sample.MemoryUsed.Value;
            cpuGHz = sample.Clock.Value;
            for (int i = 0; i < bars.Length; i++)
                Sample(bars[i], sample.Processors == null ? double.NaN : sample.Processors[i].Value);
            BarText();
            Video(DateTime.UtcNow, frame);
            Fit();
            PollAdapters();
            samples = Math.Min(60, samples + 1);
            // The menu freezes hover transitions, not the telemetry.
            if (inMenu) InvalidateVisual();
            else Tone();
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
            cpuT = cpuW = "—";
            cpuVoltage = gpuVoltage = double.NaN;
            boardFans.Clear();
            fansShown.RemoveAll(fan => fan != gpuFan);
            if (enhanced != null)
                enhanced.SelectGpu(current == null ? -1 : current.VoltageKey);
            var frame = CollectEnhanced();
            Video(DateTime.UtcNow, frame);
            Fit();
            InvalidateVisual();
        }

        static double EnhancedValue(SensorSnapshot frame, Metric metric, Unit unit, DateTime now)
        {
            var missing = new Reading(double.NaN, unit, Source.Windows, now);
            return CpuSource.Resolve(frame, metric, missing, now).Value;
        }

        string cpuT = "—", cpuW = "—";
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
            BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(hover ? 1 : .61, duration) { EasingFunction = curve });
        }

        string Accent(string vivid)
        {
            if (Tint == 0)
                return "DFE8F0";
            if (Tint == 1)
                return vivid;
            Color a = C("DFE8F0"), b = C(vivid);
            double f = Tint;
            return string.Format("{0:X2}{1:X2}{2:X2}", (byte)(a.R + (b.R - a.R) * f), (byte)(a.G + (b.G - a.G) * f), (byte)(a.B + (b.B - a.B) * f));
        }
    }
}
