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

    // Use the real consent UI but exercise only the pure decision functions.
    // This never enters Setup.Main, requests elevation or starts a child.
    static void CheckConsent(Assembly setup)
    {
        var select = setup.GetType("GlassMonitor.UiLanguage", true).GetMethod("Select");
        var action = setup.GetType("GlassMonitor.Setup", true).GetMethod("SelectedAction", Hidden);
        var pawn = setup.GetType("GlassMonitor.PawnSetup", true);
        var choose = pawn.GetMethod("Choose", Hidden);
        var valid = pawn.GetMethod("Valid", Hidden);
        using (var original = setup.GetManifestResourceStream("GlassMonitor.PawnIO"))
        using (var invalid = new MemoryStream(new byte[] { 1, 2, 3 }))
            if (!(bool)valid.Invoke(null, new object[] { original }) || (bool)valid.Invoke(null, new object[] { invalid }))
                throw new Exception("PawnIO integrity check");
        foreach (string mode in new[] { "--update", "--remove", "--offer-update", "--uninstall-host", "--invalid" })
            if (action.Invoke(null, new object[] { mode, DialogResult.Yes }) != null)
                throw new Exception("Driver offered outside opt-in flow");

        var outcome = pawn.GetMethod("Result", Hidden);
        var state = pawn.GetNestedType("State", BindingFlags.NonPublic);
        foreach (var language in new[] { "en", "zh-Hans" })
        {
            select.Invoke(null, new object[] { language });
            bool zh = language == "zh-Hans";
            foreach (int result in new[] { 0, 3010, 1641, 5 })
            foreach (string reported in new[] { "Running", "Unknown", "Present", "Missing" })
            {
                string text = (string)outcome.Invoke(null, new object[] { result, Enum.Parse(state, reported) });
                if (result == 0 && reported == "Running" ? text != null :
                    string.IsNullOrEmpty(text) || !text.Contains("PawnIO") ||
                    (text.Contains(zh ? "重启" : "Restart") != (result == 3010 || result == 1641)))
                    throw new Exception("Driver result handling");
            }
            foreach (string mode in new[] { "--install", "--repair", "--driver" })
            foreach (var desired in new[] { DialogResult.Yes, DialogResult.No, DialogResult.Cancel })
            {
                bool safe = false;
                using (var timer = new Timer { Interval = 80 })
                {
                    timer.Tick += delegate
                    {
                        if (Application.OpenForms.Count == 0) return;
                        timer.Stop();
                        var form = Application.OpenForms[0];
                        var label = form.Controls[0].Controls[0];
                        var buttons = form.Controls[0].Controls[1].Controls;
                        var cancel = (Button)form.CancelButton;
                        safe = form.AcceptButton == cancel && cancel.DialogResult == DialogResult.Cancel &&
                            cancel.Text == (zh ? "取消" : "Cancel") && form.ShowInTaskbar &&
                            label.Text.Contains("PawnIO 2.2.0") && label.Text.Contains(zh ? "共享" : "shared") &&
                            buttons.Count == 3 && buttons[0].Text == (mode == "--driver" ?
                                (zh ? "安装驱动" : "Install driver") : (zh ? "安装两项" : "Install both"));
                        foreach (Button button in buttons)
                            if (button.DialogResult == desired) { button.PerformClick(); return; }
                        form.Close();
                    };
                    timer.Start();
                    var answer = (DialogResult)choose.Invoke(null, new object[] { "Test", mode == "--repair", mode == "--driver" });
                    var command = (string)action.Invoke(null, new object[] { mode, answer });
                    string expected = desired == DialogResult.Yes ? mode == "--driver" ? mode : mode + "-with-driver" :
                        desired == DialogResult.No ? mode == "--driver" ? "" : mode : null;
                    if (!safe || answer != desired || command != expected) throw new Exception("Wrong consent " + mode);
                }
            }
        }
        Console.WriteLine("PASS PawnIO digest, 18 consent cases, default cancel, skip, reboot, failure and action isolation");
    }

    [STAThread]
    static void Main(string[] args)
    {
        var tool = Path.GetFullPath(args[0]);
        var assembly = Assembly.LoadFile(Path.Combine(Path.GetDirectoryName(tool), "GlassMonitor.exe"));
        CheckDiagnostics(assembly);
        if (Path.GetFileName(tool) == "EnhancedSetup.exe") CheckConsent(Assembly.LoadFile(tool));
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
                        cancel.Text == (code == "en" ? "OK" : "确定") &&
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
