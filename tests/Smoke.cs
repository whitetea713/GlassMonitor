using System;
using System.IO;
using System.Reflection;
using System.Security.Principal;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

// Run the release window with a portable profile. Never toggle the real Run key.
class Smoke
{
    const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    static object Field(object obj, string key) { return obj.GetType().GetField(key, Members).GetValue(obj); }

    static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    [STAThread]
    static int Main()
    {
        Check(!new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator),
              "Run this test without elevation.");
        var folder = AppDomain.CurrentDomain.BaseDirectory;
        Check(File.Exists(Path.Combine(folder, "portable.flag")), "Portable profile required");
        var app = new Application();
        var assembly = Assembly.LoadFrom(Path.Combine(folder, "GlassMonitor.exe"));
        var type = assembly.GetType("GlassMonitor.Glass", true);
        var window = (Window)Activator.CreateInstance(type);
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(7) };
        int result = 1;
        timer.Tick += delegate
        {
            timer.Stop();
            try
            {
                double cpu = ((double[])Field(window, "cpu"))[59];
                double gpu = ((double[])Field(window, "graphics"))[59];
                double ram = (double)Field(window, "ram");
                double vram = (double)Field(window, "vramMax");
                var bars = (Array)Field(window, "bars");
                int valid = 0;
                foreach (var bar in bars) if ((double)Field(bar, "load") >= 0) valid++;
                Console.WriteLine("CPU={0:F1}% GHz={1:F2}  LP={2}/{3}  RAM={4:F1} GiB  GPU={5:F1}%  GPU memory limit={6:F2} GiB",
                                  cpu, Field(window, "cpuGHz"), valid, bars.Length, ram, gpu, vram);
                Check(cpu >= 0 && cpu <= 100 && ram > 0 && (int)Field(window, "samples") > 2, "No CPU/RAM readings");
                Check(valid > 0, "Missing per-processor PDH counters");
                if (gpu < 0 || vram <= 0) Console.WriteLine("GPU data unavailable. Check device and Windows GPU counters.");
                Check((string)Field(window, "pref") == Path.Combine(folder, "Glass.ini"), "Unexpected settings location");
                type.GetMethod("BuildMenu", Members).Invoke(window, null);
                var menu = (ContextMenu)Field(window, "controls");
                foreach (int index in new[] { 0, 3, 4 })
                    Check(((MenuItem)menu.Items[index]).StaysOpenOnClick, "Menu toggle should stay open");
                var toggle = (MenuItem)menu.Items[0];
                toggle.IsChecked = true;
                toggle.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Check(bool.Parse(File.ReadAllLines(Path.Combine(folder, "Glass.ini"))[2]), "Lock not saved");
                result = 0;
            }
            catch (Exception error) { Console.Error.WriteLine(error); }
            finally { window.Close(); }
        };
        timer.Start();
        app.Run(window);
        return result;
    }
}
