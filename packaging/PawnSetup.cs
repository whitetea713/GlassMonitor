using Microsoft.Win32;
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.ServiceProcess;
using System.Windows.Forms;

namespace GlassMonitor
{
    // Only EnhancedSetup links this file. Never load a driver or execute a path
    // supplied by the profile, command line or another product's registry entry.
    internal static class PawnSetup
    {
        // Official 2.2.0 installer. The build checks Authenticode and this same digest.
        const string Digest = "1F519A22E47187F70A1379A48CA604981C4FCF694F4E65B734AAA74A9FBA3032";
        internal enum State { Unknown, Missing, Present, Running }

        static bool HasInstallRecord()
        {
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            using (var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
            using (var entry = machine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO"))
                if (entry != null) return true;
            using (var service = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\PawnIO"))
                if (service != null) return true;
            string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            if (string.IsNullOrEmpty(programFiles)) return true;
            try { File.GetAttributes(Path.Combine(programFiles, "PawnIO")); return true; }
            catch (FileNotFoundException) { return false; }
            catch (DirectoryNotFoundException) { return false; }
        }

        internal static State Current()
        {
            try
            {
                try
                {
                    using (var driver = new ServiceController("PawnIO"))
                        return driver.Status == ServiceControllerStatus.Running ? State.Running : State.Present;
                }
                catch (InvalidOperationException e)
                {
                    var error = e.InnerException as Win32Exception;
                    if (error != null && error.NativeErrorCode == 1060 && !HasInstallRecord()) return State.Missing;
                }
            }
            catch (Exception e) { Trace.WriteLine(e.Message); }
            return State.Unknown;
        }

        static string DriverInfo()
        {
            return UiLanguage.Text("可选的 PawnIO 2.2.0 签名驱动可帮助读取部分硬件的温度、功耗和风扇转速。驱动由系统上的应用共享，卸载 Glass Monitor 时会保留。",
                "The optional signed PawnIO 2.2.0 driver enables additional temperature, power and fan readings on supported hardware. It is shared with other apps and stays installed when you remove Glass Monitor.");
        }

        // This dialog has no side effects. Both Enter and Escape cancel.
        internal static DialogResult Choose(string title, bool repair, bool hostReady)
        {
            string heading = hostReady ? UiLanguage.Text("增强采集器已安装。是否安装缺少的驱动？", "The sensor host is installed. Install the missing driver?") :
                UiLanguage.Text((repair ? "增强组件不完整，将验证并重新安装。\n" : "") +
                "增强采集器将安装到 Program Files，并为当前账户创建按需运行的高权限任务。", (repair ? "The incomplete host will be validated and reinstalled.\n" : "") +
                "Setup installs the sensor host in Program Files and creates an elevated, on-demand task for this account.");
            using (var icon = LocalizedDialog.AppIcon())
            using (var form = new Form())
            {
                form.Icon = icon;
                form.Text = title;
                form.Font = SystemFonts.MessageBoxFont;
                form.FormBorderStyle = FormBorderStyle.FixedDialog;
                form.StartPosition = FormStartPosition.CenterScreen;
                form.MinimizeBox = form.MaximizeBox = false;
                form.AutoSize = true;
                form.AutoSizeMode = AutoSizeMode.GrowAndShrink;
                var layout = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, Padding = new Padding(14) };
                layout.Controls.Add(new Label { AutoSize = true, UseMnemonic = false,
                    MaximumSize = new Size(form.Font.Height * 26, 0), Margin = new Padding(5, 6, 5, 17),
                    Text = heading + "\n\n" + DriverInfo() + "\n\n" +
                        UiLanguage.Text("安装时请使用当前账户授权。", "Approve installation with this account.") });
                var buttons = new FlowLayoutPanel { AutoSize = true, Anchor = AnchorStyles.Right, WrapContents = false };
                buttons.Controls.Add(new Button { AutoSize = true, DialogResult = DialogResult.Yes,
                    Text = hostReady ? UiLanguage.Text("安装驱动", "Install driver") : UiLanguage.Text("安装两项", "Install both") });
                buttons.Controls.Add(new Button { AutoSize = true, DialogResult = DialogResult.No,
                    Text = hostReady ? UiLanguage.Text("跳过驱动", "Skip driver") : UiLanguage.Text("仅安装采集器", "Host only") });
                var cancel = new Button { AutoSize = true, DialogResult = DialogResult.Cancel, Text = UiLanguage.Text("取消", "Cancel") };
                buttons.Controls.Add(cancel);
                form.CancelButton = form.AcceptButton = cancel;
                layout.Controls.Add(buttons);
                form.Controls.Add(layout);
                form.ActiveControl = cancel;
                return form.ShowDialog();
            }
        }

        static bool Valid(Stream file)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "") == Digest;
        }

        static int Install()
        {
            string folder = Deployment.CreateSetupFolder();
            string path = Path.Combine(folder, "PawnIO_setup.exe");
            try
            {
                using (var src = Assembly.GetExecutingAssembly().GetManifestResourceStream("GlassMonitor.PawnIO"))
                using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    src.CopyTo(output);
                using (var file = File.OpenRead(path))
                {
                    if (!Valid(file)) throw new InvalidDataException();
                    // Re-check inside the elevated process, immediately before execution.
                    if (Current() != State.Missing) return 0;
                    using (var process = Process.Start(new ProcessStartInfo(path, "/S") {
                        UseShellExecute = false, WorkingDirectory = folder, CreateNoWindow = true }))
                    {
                        if (process == null) throw new IOException();
                        process.WaitForExit();
                        return process.ExitCode;
                    }
                }
            }
            finally
            {
                try { File.Delete(path); Directory.Delete(folder, false); }
                catch (Exception e) { Trace.WriteLine(e.Message); }
            }
        }

        static string Result(int code, State after)
        {
            if (code == 3010 || code == 1641) return UiLanguage.Text(
                "请在方便时重启 Windows 以完成 PawnIO 安装。此前部分读数可能不可用。",
                "Restart Windows when convenient to finish installing PawnIO. Some readings may be unavailable until then.");
            if (code == 0 && after == State.Running) return null;
            string result = code == 0 ? UiLanguage.Text("无法确认 PawnIO 正在运行。", "Could not verify that PawnIO is running.") :
                UiLanguage.Text("PawnIO 安装未完成。", "PawnIO installation did not finish.") + " (0x" + code.ToString("X8") + ")";
            return result + UiLanguage.Text("\n可继续使用现有读数。请保留 Windows 防护，按住 Shift 右键点击卡片可导出诊断报告。",
                "\nAvailable readings still work. Keep Windows protections enabled. Shift+right-click the widget to export diagnostics.");
        }

        internal static void TryInstall(string title)
        {
            // The host has already been installed. Failure of the optional component
            // must never roll it back, retry automatically or disable existing readings.
            int code;
            try { code = Current() == State.Missing ? Install() : 0; }
            catch (Exception e) { code = UiLanguage.ErrorCode(e); }
            string message = Result(code, Current());
            if (message != null) LocalizedDialog.Show(message, title, showInTaskbar: true);
        }
    }
}
