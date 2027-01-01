using System;
using System.IO;
using System.ComponentModel;
using System.Text;
using System.Reflection;
using System.Windows.Forms;

// Exercise release binaries directly. Never launch an installer or a browser.
class Guidance
{
    const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Static;
    static void CheckDiagnostics(Assembly app)
    {
        var host = app.GetType("GlassMonitor.HostDiagnostics", true);
        var policy = host.GetMethod("IsPolicyBlock", Hidden);
        var signature = host.GetMethod("IsSignatureError", Hidden);
        var offline = host.GetMethod("OfflineLabel", Hidden);
        var language = app.GetType("GlassMonitor.UiLanguage", true);
        int block = unchecked((int)0x800711C7);
        int signing = unchecked((int)0xC0000428);
        if ((int)language.GetMethod("ErrorCode").Invoke(null, new object[] { new Win32Exception(4551) }) != block)
            throw new Exception("Win32 error normalization");
        foreach (int code in new[] { 0, 5, 1, 1223, 4551, block, 1260, unchecked((int)0x800704EC),
            577, unchecked((int)0x80070241), signing, unchecked((int)0x80070005), unchecked((int)0x80004005) })
        {
            bool blocked = code == 4551 || code == block || code == 1260 || code == unchecked((int)0x800704EC);
            bool unsigned = code == 577 || code == unchecked((int)0x80070241) || code == signing;
            if (blocked != (bool)policy.Invoke(null, new object[] { code }) ||
                unsigned != (bool)signature.Invoke(null, new object[] { code })) throw new Exception("Wrong policy classification");
            foreach (bool zh in new[] { false, true })
            {
                string label = (string)offline.Invoke(null, new object[] { code, zh });
                if (!label.Contains("Shift") || label.Contains(zh ? "策略" : "Policy") != blocked ||
                    label.Contains(zh ? "签名" : "Signature") != unsigned) throw new Exception("Wrong offline status");
            }
        }
        var read = host.GetMethod("ReadVersion", Hidden);
        var report = new StringBuilder();
        string secret = "private-path-not-for-export";
        if (read.Invoke(null, new object[] { app.Location + secret, report, false }) != null ||
            !report.ToString().Contains("Installed=not detected") || report.ToString().Contains(secret) ||
            !app.GetName().Version.Equals(read.Invoke(null, new object[] { app.Location, report, true })))
            throw new Exception("Host version metadata or path disclosure");
        Console.WriteLine("PASS policy, signature, other errors, bilingual labels, version resource and missing file");
    }

    [STAThread]
    static void Main(string[] args)
    {
        var tool = Path.GetFullPath(args[0]);
        var assembly = Assembly.LoadFile(Path.Combine(Path.GetDirectoryName(tool), "GlassMonitor.exe"));
        CheckDiagnostics(assembly);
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
