using System;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

// Exercise release binaries directly. Never launch an installer or a browser.
class Guidance
{
    const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Static;
    [STAThread]
    static void Main(string[] args)
    {
        var tool = Path.GetFullPath(args[0]);
        var assembly = Assembly.LoadFile(Path.Combine(Path.GetDirectoryName(tool), "GlassMonitor.exe"));
        var type = assembly.GetType("GlassMonitor.Glass", true);
        var match = type.GetMethod("MatchesSetup", Hidden);
        if (!(bool)match.Invoke(null,new object[]{tool}) ||
            (bool)match.Invoke(null,new object[]{assembly.Location}) ||
            (bool)match.Invoke(null,new object[]{tool+".missing"})) throw new Exception("Companion binding");
        var state = type.GetNestedType("DriverState", BindingFlags.NonPublic);
        var notice = type.GetMethod("DriverNotice", Hidden);
        var language = assembly.GetType("GlassMonitor.UiLanguage").GetMethod("Select");
        Console.WriteLine("Local driver state: " + type.GetMethod("Driver", Hidden).Invoke(null,null));
        foreach (var code in new[]{"en", "zh-Hans"})
        foreach (var name in new[]{"Missing","Stopped","Unknown"})
        {
            language.Invoke(null,new object[]{code});
            bool safe = false;
            using (var timer = new Timer { Interval = 80 })
            {
                timer.Tick += delegate
                {
                    if (Application.OpenForms.Count == 0) return;
                    timer.Stop();
                    var f = Application.OpenForms[0];
                    var label = f.Controls[0].Controls[0];
                    var cancel = (Button)f.CancelButton;
                    safe = f.AcceptButton == cancel && label.Text.Contains("PawnIO") &&
                        cancel.Text == (code == "en" ? "No" : "否") &&
                        label.Text.Contains(code == "en" ? "continue" : "继续");
                    cancel.PerformClick();
                };
                timer.Start();
                notice.Invoke(null, new object[]{Enum.Parse(state,name)});
            }
            if (!safe) throw new Exception("Driver dialog " + code + " " + name);
        }
        Console.WriteLine("PASS companion validation and 6 driver prompt cases");
    }
}
