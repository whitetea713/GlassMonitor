using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

// Load package resources and dialogs without ever invoking an install or removal action.
class LocalizationTest
{
    const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
    static int checks;
    static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception(label);
        checks++;
    }

    static bool Chinese(string value)
    {
        return System.Text.RegularExpressions.Regex.IsMatch(value, @"[\u4e00-\u9fff]");
    }

    static void Dialog(Assembly app, string title, string text, bool zh, bool confirm, bool taskbar = false)
    {
        var show = app.GetType("GlassMonitor.LocalizedDialog", true).GetMethod("Show", Static);
        bool inspected = false;
        using (var timer = new Timer { Interval = 100 })
        {
            timer.Tick += delegate
            {
                if (Application.OpenForms.Count == 0) return;
                timer.Stop();
                var form = Application.OpenForms[0];
                var first = form.Controls[0];
                var label = (Label)first.Controls[0];
                var cancel = (Button)form.CancelButton;
                inspected = form.ShowInTaskbar == taskbar && label.Text == text && label.Bottom <= first.Height &&
                    cancel.Text == (confirm ? (zh ? "否" : "No") : (zh ? "确定" : "OK")) &&
                    form.AcceptButton == form.CancelButton && cancel.Visible &&
                    (!confirm || first.Controls[1].Controls[0].Text == (zh ? "是" : "Yes"));
                cancel.PerformClick();
            };
            timer.Start();
            bool accepted = (bool)show.Invoke(null, new object[] { text, title, confirm, taskbar });
            Check(inspected && !accepted, "Dialog language and safe default");
        }
    }

    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            Application.EnableVisualStyles();
            string pref = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "test.ini");
            foreach (string path in args)
            {
                var app = Assembly.LoadFile(Path.GetFullPath(path));
                var lang = app.GetType("GlassMonitor.UiLanguage", true);
                var setup = app.GetType("GlassMonitor.Setup");
                var select = lang.GetMethod("Select", Static);
                var load = lang.GetMethod("Load", Static);
                var current = lang.GetProperty("IsChinese", Static);
                var original = CultureInfo.CurrentCulture;
                foreach (var culture in new[] { "zh-CN", "zh-SG", "zh-Hans", "zh-TW", "zh-HK", "en-US", "ja-JP", "fr-FR" })
                {
                    var display = CultureInfo.GetCultureInfo(culture);
                    bool expected = culture == "zh-CN" || culture == "zh-SG" || culture == "zh-Hans";
                    bool result = (bool)lang.GetMethod("UsesChinese", Static).Invoke(null, new object[] { "system", display });
                    Check(result == expected, "System display language " + culture);
                }
                foreach (bool zh in new[] { false, true })
                {
                    string code = zh ? "zh-Hans" : "en";
                    File.WriteAllText(pref + ".language", code);
                    select.Invoke(null, new object[] { "system" });
                    load.Invoke(null, new object[] { pref });
                    Check((bool)current.GetValue(null, null) == zh, "Reload language");
                    string title = (string)lang.GetProperty("Sensors", Static).GetValue(null, null);
                    Check(Chinese(title) == zh, "Localized title");
                    string error = (string)lang.GetMethod("Error", Static).Invoke(null, new object[] { title, new IOException("raw message") });
                    Check(Chinese(error) == zh && !error.Contains("raw message") && error.Contains("0x"), "Localized error");
                    Dialog(app, title, error, zh, false);
                    if (setup != null)
                    {
                        foreach (bool remove in new[] { false, true })
                        {
                            var arg = new object[] { remove };
                            string prompt = (string)setup.GetMethod("Prompt", Static).Invoke(null, arg);
                            string success = (string)setup.GetMethod("Success", Static).Invoke(null, arg);
                            Check(Chinese(prompt) == zh && Chinese(success) == zh, "Setup language");
                            Dialog(app, title, prompt, zh, true);
                            Dialog(app, title, prompt, zh, true, true);
                        }
                    }
                }
                File.WriteAllText(pref + ".language", "invalid");
                load.Invoke(null, new object[] { pref });
                Check((string)lang.GetProperty("Preference", Static).GetValue(null, null) == "system", "Bad preference");
                Check(original == CultureInfo.CurrentCulture, "Numeric culture unchanged");
            }
            Console.WriteLine("PASS {0} localization checks", checks);
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
    }
}
