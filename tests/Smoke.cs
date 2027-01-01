using System;
using System.IO;
using System.Reflection;
using System.Security.Principal;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using System.Windows.Threading;

// Run the release window with a portable profile. Never toggle the real Run key.
class Smoke
{
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr hwnd, int direction);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();

    static bool Above(IntPtr upper, IntPtr lower)
    {
        for (int i = 0; i < 1024 && upper != IntPtr.Zero; i++)
        {
            upper = GetWindow(upper, 2);
            if (upper == lower) return true;
        }
        return false;
    }

    static void Pin(Window window, ContextMenu menu, bool enabled)
    {
        var item = (MenuItem)menu.Items[1];
        var foreground = GetForegroundWindow();
        item.IsChecked = enabled;
        item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        var card = new WindowInteropHelper(window).Handle;
        var pane = (IntPtr)Field(window, "pane");
        Check(menu.IsOpen && window.Topmost == enabled && item.IsChecked == enabled, "Pin toggle");
        Check(GetForegroundWindow() == foreground, "Toggle changed foreground window");
        Check(((GetWindowLong(card, -20) & 8) != 0) == enabled, "Native topmost");
        if (pane != IntPtr.Zero)
            Check(((GetWindowLong(pane, -20) & 8) != 0) == enabled && Above(card, pane), "Backdrop order");
        var popup = ((HwndSource)PresentationSource.FromVisual(menu)).Handle;
        Check(Above(popup, card), "Menu covered by card");
        var glass = (Window)Field(window, "menuLayer");
        if (glass != null && glass.IsVisible)
        {
            var handle = new WindowInteropHelper(glass).Handle;
            Check(Above(popup, handle) && Above(handle, card), "Menu backdrop order");
        }
        Check((Array.IndexOf(File.ReadAllLines((string)Field(window, "pref")), "Topmost=True") >= 0) == enabled, "Pin not saved");
    }
    const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    static object Field(object obj, string key) { return obj.GetType().GetField(key, Members).GetValue(obj); }

    static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    static void CheckButtons(MenuItem item)
    {
        bool before = item.IsChecked;
        int clicks = 0;
        RoutedEventHandler clicked = delegate { clicks++; };
        item.Click += clicked;
        foreach (MouseButton button in new[] { MouseButton.Right, MouseButton.Left, MouseButton.Middle, MouseButton.XButton1, MouseButton.XButton2 })
        foreach (bool down in new[] { true, false })
        {
            var input = new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, button)
                { RoutedEvent = down ? Mouse.PreviewMouseDownEvent : Mouse.PreviewMouseUpEvent };
            item.RaiseEvent(input);
            Check(input.Handled == (button != MouseButton.Left),
                "Unexpected menu input " + item.Header + " " + button + (down ? " down" : " up"));
            // Never send a live left click to login, enhanced mode or exit in a smoke test.
            if (button == MouseButton.Left) continue;
            input.RoutedEvent = down ? Mouse.MouseDownEvent : Mouse.MouseUpEvent;
            item.RaiseEvent(input);
        }
        item.Click -= clicked;
        Check(clicks == 0 && item.IsChecked == before, "Unexpected menu action");
    }

    static void FinishPage(Window window)
    {
        // Advance just the menu clock. The widget sampler runs independently.
        var type = window.GetType();
        var paint = type.GetMethod("PaintMenu", Members);
        double time = (double)type.GetProperty("MotionTime", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null, null);
        paint.Invoke(window, new object[]{time + .4});
        paint.Invoke(window, new object[]{time + .8});
        window.UpdateLayout();
    }

    static void CheckPageButton(Button button)
    {
        int count = 0;
        RoutedEventHandler clicked = delegate { count++; };
        button.Click += clicked;
        foreach (MouseButton b in new[] { MouseButton.Right, MouseButton.Middle, MouseButton.XButton1, MouseButton.XButton2 })
        foreach (bool down in new[] { true, false })
            button.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, b)
                { RoutedEvent = down ? Mouse.MouseDownEvent : Mouse.MouseUpEvent });
        button.Click -= clicked;
        Check(count == 0, "Secondary actions should only accept a left click");
    }

    static void ClosePopup(ContextMenu menu)
    {
        var popup = (HwndSource)PresentationSource.FromVisual(menu);
        var escape = new KeyEventArgs(Keyboard.PrimaryDevice, popup, Environment.TickCount, Key.Escape)
            { RoutedEvent = Keyboard.PreviewKeyDownEvent };
        menu.RaiseEvent(escape);
        Check(escape.Handled && !menu.IsOpen && !menu.IsKeyboardFocusWithin &&
            Mouse.Captured != menu, "Exit should release input before the fade");
        if (SystemParameters.ClientAreaAnimation && SystemParameters.MenuAnimation)
        {
            var plane = (Border)menu.Template.FindName("plane", menu);
            Check(!popup.IsDisposed && popup == PresentationSource.FromVisual(menu) &&
                plane.Background != null && plane.Opacity == 1 &&
                (GetWindowLong(popup.Handle, -20) & 0x08000020) == 0x08000020,
                "Exit must retain the original popup plane without blocking clicks");
        }
        var wait = new DispatcherFrame();
        menu.Dispatcher.BeginInvoke(new Action(delegate { wait.Continue = false; }), DispatcherPriority.ApplicationIdle);
        Dispatcher.PushFrame(wait);
    }

    static void MenuInput(Window window, ContextMenu menu)
    {
        bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
        window.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Right)
            { RoutedEvent = UIElement.MouseRightButtonUpEvent });
        Check(menu.IsOpen, "Right click on widget should open menu");
        menu.UpdateLayout();
        var plate = (Grid)menu.Template.FindName("plate", menu);
        var plane = (Border)menu.Template.FindName("plane", menu);
        Check(!plane.IsHitTestVisible, "Animation overlay must not capture input");
        if (plane.Background != null)
        {
            var brush = (System.Windows.Media.ImageBrush)plane.Background;
            var image = (System.Windows.Media.Imaging.BitmapSource)brush.ImageSource;
            var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(menu);
            Check(plate.Opacity == 0 && image.IsFrozen &&
                image.PixelWidth == Math.Round(plate.ActualWidth * dpi.DpiScaleX) &&
                image.PixelHeight == Math.Round(plate.ActualHeight * dpi.DpiScaleY),
                "Menu should animate a single frozen image at popup DPI");
        }
        int count = 0;
        var export = (MenuItem)menu.Items[7];
        Check(menu.Items.Count == 10 && menu.Items[2] is Separator && menu.Items[8] is Separator &&
              (string)((MenuItem)menu.Items[9]).Tag == "quit", "Menu groups and quit action");
        Check(export.Visibility == (shift ? Visibility.Visible : Visibility.Collapsed) && (string)export.Tag == "diagnostics",
              "Shift=" + shift + " export=" + export.Visibility + " tag=" + export.Tag);
        foreach (object entry in menu.Items)
        {
            var item = entry as MenuItem;
            if (item == null || item == export) continue;
            CheckButtons(item);
            count++;
        }
        Check(count == 7, "Expected seven main menu actions");
        Check(!window.Topmost && !((MenuItem)menu.Items[1]).IsChecked, "Pin should default off");
        Pin(window, menu, true);
        Check(plane.Background == null && plate.Opacity == 1, "First toggle should reveal live controls");
        var gpu = (MenuItem)menu.Items[4];
        var language = (MenuItem)menu.Items[6];
        Check(!gpu.HasItems && !language.HasItems, "Page entries must never spawn native submenus");
        var gpuRows = (StackPanel)Field(window, "gpuChoices");
        var languages = (StackPanel)Field(window, "languageChoices");
        Check(languages.Children.Count == 3, "Language choices");
        foreach (var parent in new[] { gpu, language })
        {
            if (!parent.IsVisible) continue;
            int id = parent == gpu ? 4 : 6;
            parent.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            FinishPage(window);
            Check((int)Field(window, "pageId") == id && !(bool)Field(window, "menuTicking"),
                "Single-frame page did not settle");
            var list = parent == gpu ? gpuRows : languages;
            foreach (var row in list.Children)
                if (row is Button) { CheckPageButton((Button)row); count++; }
            var escape = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(menu),
                Environment.TickCount, Key.Escape) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            menu.RaiseEvent(escape);
            FinishPage(window);
            Check(escape.Handled && menu.IsOpen && (int)Field(window, "pageId") == 0, "Esc from page");
            Check(parent.IsKeyboardFocusWithin && parent.IsHighlighted &&
                !((MenuItem)menu.Items[0]).IsHighlighted, "Restore page entry focus without highlighting Lock");
        }

        var type = window.GetType();
        var target = type.GetField("targetBar", Members);
        var bar = ((Array)Field(window, "bars")).GetValue(0);
        var file = (string)Field(window, "pref") + ".language";
        double originalWidth = menu.Width;
        foreach (int index in new[] { 2, 1, 0 })
        {
            language.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            FinishPage(window);
            var item = (Button)languages.Children[index];
            item.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            FinishPage(window);
            menu.UpdateLayout();
            Check(menu.IsOpen && (int)Field(window, "pageId") == 0 && item.Tag != null, "Language menu selection");
            Check(File.ReadAllText(file) == (string)item.CommandParameter, "Language not persisted");
            if (index == 0) break;
            bool en = index == 2;
            Check((string)((MenuItem)menu.Items[1]).Header == (en ? "Always on Top" : "始终置顶"), "Pin translation");
            Check((string)export.Header == (en ? "Export Diagnostics…" : "导出诊断报告…"), "Export translation");
            Check(((TextBlock)((DockPanel)language.Header).Children[1]).Text == (en ? "Language" : "语言") && menu.Width == (en ? 258 : 206), "Menu translation");
            Check(((TextBlock)Field(window, "modeStatus")).Text == (en ? "Basic mode" : "基础模式"), "Sensor status translation");
            if (gpuRows.Children.Count > 0)
            {
                var lines = (StackPanel)((Button)gpuRows.Children[0]).Content;
                Check(((TextBlock)lines.Children[0]).Text == (en ? "Automatic" : "自动选择"), "Stale GPU choices");
            }
            target.SetValue(window, bar);
            type.GetMethod("BarText", Members).Invoke(window, null);
            Check(((TextBlock)Field(window, "tipLine")).Text.StartsWith(en ? "Physical core " : "物理核心 "), "Tooltip language");
            Check(System.Text.RegularExpressions.Regex.IsMatch(((TextBlock)Field(window, "tipDetail")).Text, @"[\u4e00-\u9fff]") != en, "Core type language");
            target.SetValue(window, null);
        }
        Check(menu.Width == originalWidth, "Restore system language");
        Pin(window, menu, false);
        Check(menu.IsOpen, "Right click closed menu");
        ClosePopup(menu);
        Check(!(bool)Field(window, "inMenu") && Mouse.Captured != menu, "Closed popup kept input");
        var curtain = (Window)Field(window, "menuLayer");
        if (curtain != null && curtain.IsVisible)
        {
            var handle = new WindowInteropHelper(curtain).Handle;
            Check(!curtain.IsHitTestVisible && (GetWindowLong(handle, -20) & 0x08000020) == 0x08000020,
                "Exit animation must be click-through and non-activating");
        }
        var show = type.GetMethod("ShowMenu", Members);
        show.Invoke(window, new object[]{true});
        menu.UpdateLayout();
        Check(menu.IsOpen && export.IsVisible && export.IsEnabled && export.ActualHeight > 0, "Shift menu " + menu.IsOpen + " " + export.Visibility + " " + export.ActualHeight);
        CheckButtons(export);
        ClosePopup(menu);
        show.Invoke(window, new object[]{false});
        Check(export.Visibility == Visibility.Collapsed, "Shift should not persist");
        menu.IsOpen = false;
        string widget = (string)type.GetMethod("WidgetSnapshot", Members).Invoke(window, null);
        var build = type.GetMethod("BuildReport", BindingFlags.Static | BindingFlags.NonPublic);
        string basic = (string)build.Invoke(null, new object[]{widget, false, false});
        Check(basic.Contains("0.5.4 (0.5.4.0)") && !basic.Contains("CodeIntegrity") &&
              !basic.Contains("LastTaskResult="), "Basic diagnostics should skip host and policy probes");
        Check(basic.Contains("CPU threads=" + Field(window, "logicalCount") + " "), "CPU logical processor count");
        Check(basic.Contains("[Fan display]") && !basic.Contains("[Fan diagnostics v2]"), "No host capture in basic mode");
        Check(basic.Contains("[Widget history 60s]") && basic.Contains("HostUTC CPU_C CPU_W") &&
            !basic.Contains("[SensorHost history 60s]"), "local history without enhanced capture");
        Check(basic.Contains("Enhanced Sensors off") && !basic.Contains(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)) &&
              !basic.Contains("S-1-5-") && !basic.Contains("_luid_") && !basic.Contains("PCI\\"), "Basic report privacy");
        Console.WriteLine("PASS menu input on {0} items + Shift diagnostics and basic export", count);
    }

    [STAThread]
    static int Main(string[] args)
    {
        Check(!new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator),
              "Run this test without elevation.");
        var folder = AppDomain.CurrentDomain.BaseDirectory;
        Check(File.Exists(Path.Combine(folder, "portable.flag")), "Portable profile required");
        var app = new Application();
        var assembly = Assembly.LoadFrom(Path.Combine(folder, "GlassMonitor.exe"));
        var type = assembly.GetType("GlassMonitor.Glass", true);
        const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Static;
        var usable = type.GetNestedType("Passive", BindingFlags.NonPublic).GetMethod("Usable", hidden);
        Func<int, double, bool> accepts = (status, n) => (bool)usable.Invoke(null, new object[]{status, n});
        Check(accepts(0, 0) && accepts(1, 7) && !accepts(unchecked((int)0x800007D1), 0) &&
            !accepts(unchecked((int)0xC0000BBA), 9) && !accepts(0, double.PositiveInfinity) &&
            !accepts(0, double.NaN) && !accepts(1, -1), "GPU instance validity");
        var all = type.GetNestedType("SystemCollector", BindingFlags.NonPublic).GetMethod("AllGroups", hidden);
        var reading = assembly.GetType("GlassMonitor.Reading");
        var values = Array.CreateInstance(reading, 96);
        Func<uint, double> load = active => (double)all.Invoke(null, new object[]{values, active});
        for (int i = 0; i < 96; i++)
            values.SetValue(Activator.CreateInstance(reading, i < 64 ? 0.0 : 90.0,
                Enum.Parse(assembly.GetType("GlassMonitor.Unit"), "Percent"),
                Enum.Parse(assembly.GetType("GlassMonitor.Source"), "Pdh"), DateTime.UtcNow,
                Enum.Parse(assembly.GetType("GlassMonitor.Status"), "Valid")), i);
        Check(load(96) == 30 && double.IsNaN(load(97)), "Multi-group coverage");
        values.SetValue(Activator.CreateInstance(reading), 95);
        Check(double.IsNaN(load(96)), "Missing processor data");
        Console.WriteLine("PASS PDH statuses and multi-group load");
        var window = (Window)Activator.CreateInstance(type);
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(7) };
        int result = 1;
        int indexToCheck = -1;
        bool cycling = args.Length > 1 && args[1] == "cycle";
        timer.Tick += delegate
        {
            timer.Stop();
            try
            {
                var display = Field(window, "state");
                var model = display.GetType();
                Func<string, double> metric = name => (double)model.GetProperty(name).GetValue(display, null);
                double cpu = ((System.Collections.Generic.IList<double>)Field(display, "Cpu"))[59];
                double gpu = ((System.Collections.Generic.IList<double>)Field(display, "Graphics"))[59];
                double ram = metric("Ram"), vram = metric("VramMax");
                double ghz = metric("GpuGHz"), heat = metric("GpuTemperature"), watts = metric("GpuPower");
                int logicalCount = (int)Field(window, "logicalCount");
                int valid = 0;
                var processor = model.GetMethod("ProcessorLoad");
                for (int i = 0; i < logicalCount; i++)
                    if ((double)processor.Invoke(display, new object[] { i }) >= 0) valid++;
                Console.WriteLine("CPU={0:F1}% GHz={1:F2}  LP={2}/{3}  RAM={4:F1} GiB  GPU={5:F1}%  GPU memory limit={6:F2} GiB",
                                  cpu, metric("CpuGHz"), valid, logicalCount, ram, gpu, vram);
                Console.WriteLine("GPU clock={0} GHz temperature={1} power={2} fans={3}",
                    ghz, heat, watts,
                    ((System.Collections.IList)Field(display, "Fans")).Count);
                if (cycling)
                {
                    var devices = (Array)Field(window, "devices");
                    Check(devices.Length > 1, "Cycle test requires multiple GPUs");
                    foreach (var device in devices)
                        Console.WriteLine("  {0} state={1}", Field(Field(device, "card"), "Name"), Field(device, "power"));
                    var frame = Field(window, "current");
                    var card = Field(frame, "card");
                    var chosen = (string)Field(window, "chosen");
                    bool integrated = (bool)Field(card, "Integrated");
                    int state = (int)Field(frame, "power");
                    Console.WriteLine("{0} {1} power={2} shared={3}", chosen == "" ? "auto" : "manual",
                        Field(card, "Name"), state, Field(frame, "unified"));
                    if (indexToCheck >= 0 && indexToCheck < devices.Length)
                    {
                        Check(devices.GetValue(indexToCheck) == frame && chosen == (string)Field(card, "Id"), "manual selection");
                        if (integrated || state != 1)
                            Check(Field(frame, "details") == null && double.IsNaN(ghz) &&
                                double.IsNaN(heat) && double.IsNaN(watts), "leaked GPU details");
                        if (state > 1) Check(gpu < 0 && vram == 0, "sleeping device data");
                    }
                    else Check(chosen == "", "auto selection");
                    if (indexToCheck < devices.Length)
                    {
                        if (indexToCheck < 0) type.GetMethod("BuildMenu", Members).Invoke(window, null);
                        type.GetMethod("GpuHeader", Members).Invoke(window, null);
                        var rows = ((StackPanel)Field(window, "gpuChoices")).Children;
                        Check(rows.Count == devices.Length + 2 && rows[1] is Border, "GPU page");
                        int next = indexToCheck + 1;
                        var choice = (Button)rows[next == devices.Length ? 0 : next + 2];
                        choice.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        Check(choice.Tag != null, "Selected GPU check");
                        Check((string)Field(window, "chosen") == (string)choice.CommandParameter, "GPU choice applied");
                        indexToCheck++;
                        timer.Interval = TimeSpan.FromSeconds(4);
                        timer.Start();
                        return;
                    }
                }
                if (args.Length > 0 && args[0] == "Nvml")
                {
                    Check(ghz > 0 && !double.IsNaN(heat) &&
                          !double.IsNaN(watts), "Expected live NVIDIA readings");
                    var fans = (System.Collections.IList)Field(display, "Fans");
                    if (fans.Count > 0)
                        Console.WriteLine("Fan group RPM={0}", fans[0].GetType().GetProperty("speed").GetValue(fans[0], null));
                }
                if (args.Length > 0 && args[0] == "Passive")
                    Check(gpu >= 0 && vram > 0 && double.IsNaN(ghz) &&
                          double.IsNaN(heat) && double.IsNaN(watts),
                          "Expected Windows fallback without NVML");
                if (File.Exists(Path.Combine(folder, "sample.bin")))
                {
                    byte[] bytes = File.ReadAllBytes(Path.Combine(folder, "sample.bin"));
                    var utc = new DateTime(BitConverter.ToInt64(bytes,16), DateTimeKind.Utc);
                    var protocol = assembly.GetType("GlassMonitor.SensorProtocol", true);
                    var frame = protocol.GetMethod("Decode").Invoke(null, new object[]{bytes,false,utc});
                    var method = model.GetMethod("UpdateFans", Members);
                    var details = Field(Field(window, "current"), "details");
                    // Align the separately sampled GPU fan with the recorded board clock.
                    if (details != null)
                    {
                        var fanReading = Field(details, "Fan");
                        details = Activator.CreateInstance(details.GetType(), utc, double.NaN, double.NaN, double.NaN, Field(fanReading,"Value"));
                    }
                    for (int i = 0; i < 6; i++)
                    {
                        method.Invoke(display, new object[]{frame,utc,details});
                        type.GetMethod("Fit", Members).Invoke(window,null);
                    }
                    var fans = (System.Collections.IList)Field(display, "Fans");
                    var seen = new System.Collections.Generic.HashSet<string>();
                    foreach (var fan in fans)
                    {
                        string label = (string)fan.GetType().GetProperty("name").GetValue(fan,null);
                        double rpm = (double)fan.GetType().GetProperty("speed").GetValue(fan,null);
                        Console.WriteLine("UI replay {0} {1} RPM", label, rpm);
                        Check(seen.Add(label) && rpm >= 0, "Duplicate or unavailable RPM");
                    }
                    Check(seen.Contains("CPU") && seen.Contains("CASE") && !seen.Contains("AIO"), "Unused pump header hidden");
                    Check((int)Field(window,"fanRows") == (fans.Count+2)/3, "Dynamic fan rows");
                    var snap = type.GetMethod("WidgetSnapshot", Members);
                    string hiddenPump = (string)snap.Invoke(window, null);
                    Check(hiddenPump.Contains("AIO 0 rpm | Board.Vendor | hidden: unconfirmed pump header"),
                        "Explain hidden pump");
                    if (Field(Field(window, "current"), "details") != null)
                        Check(hiddenPump.Contains("NVML fan count code=") && hiddenPump.Contains("driver expected speed"),
                            "NVML fan diagnostics in widget snapshot");
                    var entries = (Array)Field(frame, "Entries");
                    object pump = null;
                    foreach (var e in entries)
                        if (Convert.ToInt32(Field(e,"Instance")) == 2401) pump = e;
                    Check(pump != null, "Replay needs zero AIO pump");
                    var r = Field(pump,"Reading");
                    object active = Activator.CreateInstance(r.GetType(), 850.0, Field(r,"Unit"), Field(r,"Source"),utc,Field(r,"Status"));
                    var one = Array.CreateInstance(pump.GetType(),1);
                    one.SetValue(Activator.CreateInstance(pump.GetType(),Field(pump,"Metric"),Field(pump,"Instance"),active),0);
                    var running = Activator.CreateInstance(frame.GetType(),Field(frame,"State"),one);
                    method.Invoke(display, new object[]{running,utc,details});
                    Check(fans.Count == seen.Count+1,"Running pump missing");
                    method.Invoke(display, new object[]{frame,utc,details});
                    Check(fans.Count == seen.Count+1 && (double)fans[fans.Count-1].GetType().GetProperty("speed").GetValue(fans[fans.Count-1],null)==0, "Stopped pump should stay visible");
                    string stopped = (string)snap.Invoke(window, null);
                    Check(stopped.Contains("AIO 0 rpm | SensorHost") && !stopped.Contains("AIO 0 rpm | Board.Vendor | hidden"),
                        "Known pump stopped without being hidden");
                    Console.WriteLine("PASS fan report distinguishes hidden and stopped pumps");
                    method.Invoke(display, new object[]{frame,utc.AddSeconds(6),null});
                    Check(fans.Count <= 1, "Expired board fans not removed");
                }
                Check(cpu >= 0 && cpu <= 100 && ram > 0 && (int)model.GetProperty("Samples").GetValue(display, null) > 2, "No CPU/RAM readings");
                Check(valid > 0, "Missing per-processor PDH counters");
                if (gpu < 0 || vram <= 0) Console.WriteLine("GPU data unavailable. Check device and Windows GPU counters.");
                Check((string)Field(window, "pref") == Path.Combine(folder, "Glass.ini"), "Unexpected settings location");
                if (!cycling) type.GetMethod("BuildMenu", Members).Invoke(window, null);
                var menu = (ContextMenu)Field(window, "controls");
                try { MenuInput(window, menu); }
                finally { menu.IsOpen = false; }
                foreach (int index in new[] { 0, 1, 3, 4, 5 })
                    Check(((MenuItem)menu.Items[index]).StaysOpenOnClick, "Menu toggle should stay open");
                var mode = (MenuItem)menu.Items[5];
                Check(mode.IsCheckable && !mode.IsChecked && Field(window,"enhanced")==null, "Default basic mode");
                File.WriteAllText(Path.Combine(folder,"Glass.ini.mode"),"basic");
                Check(false.Equals(type.GetMethod("ModePreference", Members).Invoke(window, null)), "Remember basic mode");
                File.WriteAllText(Path.Combine(folder,"Glass.ini.mode"),"enhanced");
                Check(true.Equals(type.GetMethod("ModePreference", Members).Invoke(window, null)), "Remember enhanced mode");
                var toggle = (MenuItem)menu.Items[0];
                toggle.IsChecked = true;
                toggle.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Check(bool.Parse(File.ReadAllLines(Path.Combine(folder, "Glass.ini"))[2]), "Lock not saved");
                result = 0;
            }
            catch (Exception error) { Console.Error.WriteLine(error); }
            finally
            {
                // Let the popup finish its asynchronous close before shutting down WPF.
                if (!timer.IsEnabled)
                {
                    var finish = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
                    finish.Tick += delegate { finish.Stop(); app.Shutdown(); };
                    finish.Start();
                }
            }
        };
        timer.Start();
        app.Run(window);
        Check(!(bool)Field(window, "menuTicking") && Field(window, "menuLayer") == null &&
            Field(window, "menuPlane") == null &&
            ((System.Windows.Media.ImageBrush)Field(window, "shadowBrush")).ImageSource == null,
            "Menu release on shutdown");
        Check((int)Field(window, "gpuState") == 2, "GPU shutdown ownership");
        Console.WriteLine("WPF dispatcher stopped");
        return result;
    }
}
