using System;
using System.Windows;
using System.Globalization;
using System.IO;
using Microsoft.Win32;

namespace GlassMonitor
{
    internal partial class Glass : Window
    {
        // Portable mode is explicit. Never probe a different installation or its startup value.
        readonly string pref = Path.Combine(UiLanguage.SettingsDirectory(), "Glass.ini");
        const string runValue = "GlassMonitor.Basic";
        static double Coordinate(string s)
        {
            double v;
            if (!double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && !double.TryParse(s.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v))
                throw new FormatException();
            if (double.IsNaN(v) || Math.Abs(v) > 100000)
                throw new FormatException();
            return v;
        }

        void LoadSettings()
        {
            try
            {
                if (File.Exists(pref))
                {
                    var values = File.ReadAllLines(pref);
                    if (values.Length >= 3)
                    {
                        var x = Coordinate(values[0]);
                        var y = Coordinate(values[1]);
                        bool value = bool.Parse(values[2]);
                        Left = x;
                        Top = y;
                        locked = value;
                        Topmost = values[values.Length - 1] == "Topmost=True";
                        placement = values;
                    }
                }
            }
            catch
            {
                Home();
            }

            try
            {
                if (File.Exists(DeviceFile))
                {
                    string id = File.ReadAllText(DeviceFile).Trim();
                    if (id.IndexOf("_luid_", StringComparison.OrdinalIgnoreCase) < 0) chosen = id;
                }
            }
            catch
            {
            }
        }

        static void WriteSetting(string path, string content)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(tmp, content);
                if (File.Exists(path))
                    File.Replace(tmp, path, null);
                else
                    File.Move(tmp, path);
            }
            finally
            {
                try { File.Delete(tmp); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        string[] placement;
        bool SavePosition()
        {
            if (Save()) return true;
            LocalizedDialog.Show(UiLanguage.Text("无法保存位置或锁定状态，请检查设置目录是否可写。",
                "Could not save position or lock state. Check that the settings folder is writable."));
            return false;
        }

        bool Save(bool? pinned = null)
        {
            try
            {
                var lines = new System.Collections.Generic.List<string>
                {
                    Left.ToString("R", CultureInfo.InvariantCulture),
                    Top.ToString("R", CultureInfo.InvariantCulture),
                    locked.ToString()
                };
                int[] r = new int[4];
                if (hw != IntPtr.Zero && GetWindowRect(hw, r) && WindowState == WindowState.Normal)
                {
                    var info = Info(MonitorFromWindow(hw, 2));
                    var a = info.work;
                    double fx = (r[0] - a.left) / (double)Math.Max(1, a.right - a.left - (r[2] - r[0]));
                    double fy = (r[1] - a.top) / (double)Math.Max(1, a.bottom - a.top - (r[3] - r[1]));
                    lines.Add(info.device);
                    lines.Add(fx.ToString("R", CultureInfo.InvariantCulture));
                    lines.Add(fy.ToString("R", CultureInfo.InvariantCulture));
                }

                // Keep the existing position and monitor fields compatible with older profiles.
                if (pinned ?? Topmost) lines.Add("Topmost=True");
                WriteSetting(pref, string.Join(Environment.NewLine, lines) + Environment.NewLine);
                return true;
            }
            catch
            {
                return false;
            }
        }

        string DeviceFile
        {
            get
            {
                return pref + ".gpu";
            }
        }

        const string runKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        string startupCmd
        {
            get
            {
                return "\"" + System.Reflection.Assembly.GetExecutingAssembly().Location + "\"" +
                    (Array.IndexOf(Environment.GetCommandLineArgs(), "--enhanced") >= 0 ? " --enhanced" : "");
            }
        }

        bool AutoRun()
        {
            try
            {
                return string.Equals(Registry.GetValue(@"HKEY_CURRENT_USER\" + runKey, runValue, "") as string, startupCmd, StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }
    }
}
