using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.ServiceProcess;
using System.Threading;

namespace GlassMonitor
{
    internal partial class Glass
    {
        internal const string Releases = "https://github.com/whitetea713/GlassMonitor/releases/latest";
        internal static readonly string InstalledApp = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Programs", "GlassMonitor", "GlassMonitor.exe");
        internal static bool Installed
        {
            get { return string.Equals(typeof(Glass).Assembly.Location, InstalledApp, StringComparison.OrdinalIgnoreCase); }
        }

        bool installing;
        internal bool SwitchToInstalled;
        enum DriverState { Unknown, Missing, Stopped, Running }

        static string DriverSummary() { return "PawnIO=" + Driver(); }

        static DriverState Driver()
        {
            try
            {
                using (var driver = new ServiceController("PawnIO"))
                    return driver.Status == ServiceControllerStatus.Running ? DriverState.Running : DriverState.Stopped;
            }
            catch (InvalidOperationException e)
            {
                var error = e.InnerException as Win32Exception;
                if (error != null && error.NativeErrorCode == 1060) return DriverState.Missing;
            }
            catch (Win32Exception) { }
            catch (UnauthorizedAccessException) { }
            return DriverState.Unknown;
        }

        static void Visit(string site)
        {
            try { Process.Start(new ProcessStartInfo(site) { UseShellExecute = true }); }
            catch (Exception e) { LocalizedDialog.Show(UiLanguage.Error(site, e)); }
        }

        static void DriverNotice(DriverState state)
        {
            if (state == DriverState.Running) return;
            string reason = state == DriverState.Missing ? UiLanguage.Text("未检测到 PawnIO 驱动。", "PawnIO was not detected.") :
                state == DriverState.Stopped ? UiLanguage.Text("检测到 PawnIO，但驱动当前未运行。", "PawnIO is installed but not running.") :
                UiLanguage.Text("无法确认 PawnIO 驱动状态。", "Could not determine PawnIO status.");
            LocalizedDialog.Show(reason + UiLanguage.Text(
                "\n部分温度、功耗或风扇读数可能缺失。仍可继续使用，现有驱动保持不变。",
                "\nSome temperature, power or fan readings may be unavailable. You can continue using the widget. Existing drivers will be left alone.") +
                (state == DriverState.Missing ? UiLanguage.Text(
                    "\n要添加可选驱动，请在安装版中开启增强采集。",
                    "\nTurn on Enhanced Sensors in the installed app to add the optional driver.") : ""),
                UiLanguage.Sensors);
        }

        void GuideSensors()
        {
            if (installing || enhanced != null) return;
            if (!HostInstallation.Available())
            {
                BeginSetup();
                return;
            }
            var state = Driver();
            if (state == DriverState.Missing && Installed)
            {
                BeginSetup();
                return;
            }
            DriverNotice(state);
            SetEnhanced(true);
        }

        // Bind each release to the exact setup binary packaged with it.
        static bool MatchesSetup(string tool)
        {
            if (!File.Exists(tool) || (File.GetAttributes(tool) & FileAttributes.ReparsePoint) != 0) return false;
            using (var expected = typeof(Glass).Assembly.GetManifestResourceStream("GlassMonitor.Companion"))
            {
                if (expected == null) return false;
                using (var reader = new StreamReader(expected))
                using (var sha = System.Security.Cryptography.SHA256.Create())
                using (var file = File.OpenRead(tool))
                    return reader.ReadToEnd().Trim() == BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "");
            }
        }

        void BeginSetup()
        {
            bool portable = !Installed;
            string tool = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, portable ? "Install.exe" : "EnhancedSetup.exe");
            string language = UiLanguage.IsChinese ? "zh-Hans" : "en";
            try
            {
                if (!MatchesSetup(tool))
                {
                    if (LocalizedDialog.Show(UiLanguage.Text("缺少匹配的安装文件。请重新运行安装程序或完整解压便携包。打开正式版下载页？",
                        "Matching setup files are missing. Run the installer again or extract the entire portable ZIP. Open the latest release page?"), "Glass Monitor", true))
                        Visit(Releases);
                    return;
                }
                if (portable && !LocalizedDialog.Show(UiLanguage.Text(
                    "增强采集需要安装组件。是否为当前用户安装 Glass Monitor，添加开始菜单和卸载入口，并切换到安装版？\n\n随后会单独请求管理员授权。选择“否”保留便携模式。请仅运行来自可信发行包的安装程序。",
                    "Enhanced Sensors needs an installed component. Install Glass Monitor for this account, add Start and Uninstall entries, and switch to the installed copy?\n\nElevation is requested separately. Choose No to stay portable. Use a trusted release only."),
                    UiLanguage.Sensors, true)) return;

                string args = portable ? "/FROMWIDGET=1 /LANG=" + (UiLanguage.IsChinese ? "zh" : "en") : "--enable " + language;
                var child = new Process();
                try
                {
                    child.StartInfo = new ProcessStartInfo(tool, args) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(tool) };
                    if (!child.Start()) throw new InvalidOperationException();
                    installing = true;
                    if (controls != null) UpdateMode();
                    // Wait on a worker, so the UI keeps sampling during the wizard and UAC.
                    ThreadPool.QueueUserWorkItem(delegate
                    {
                        int exitCode = -1;
                        try { using (child) { child.WaitForExit(); exitCode = child.ExitCode; } }
                        catch (Exception error) { Diagnostics.Fault("setup-wait", error); Trace.WriteLine(error.Message); }
                        if (Dispatcher.HasShutdownStarted) return;
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            installing = false;
                            if (!IsLoaded) return;
                            // Other exit codes include user cancellation or a message already shown by setup.
                            if (HostDiagnostics.IsPolicyBlock(exitCode) || HostDiagnostics.IsSignatureError(exitCode))
                                SetupFailure(exitCode);
                            if (exitCode == 0 && portable && File.Exists(InstalledApp))
                            {
                                SwitchToInstalled = true;
                                Close();
                                return;
                            }
                            if (exitCode == 0 && !portable && HostInstallation.Available())
                            {
                                // A deliberate skip, reboot or failed install has already
                                // been handled by setup. Never prompt a second time.
                                SetEnhanced(true);
                            }
                            if (controls != null) UpdateMode();
                        }));
                    });
                }
                catch { child.Dispose(); throw; }
            }
            catch (Exception e)
            {
                installing = false;
                int code = UiLanguage.ErrorCode(e);
                if (code != unchecked((int)0x800704C7)) SetupFailure(code); // User cancelled.
            }
        }

        static void SetupFailure(int code)
        {
            Diagnostics.Fault("setup code=0x" + code.ToString("X8"));
            string message = HostDiagnostics.IsPolicyBlock(code) ?
                UiLanguage.Text("Windows 策略阻止了安装。", "Windows policy blocked setup.") :
                HostDiagnostics.IsSignatureError(code) ?
                UiLanguage.Text("Windows 无法验证安装文件的签名。", "Windows could not verify a setup file's signature.") :
                UiLanguage.Text("无法启动安装程序。", "Could not launch setup.");
            LocalizedDialog.Show(message + " (0x" + code.ToString("X8") + ")" + UiLanguage.Text(
                "\n\n仍可使用基础模式。按住 Shift 右键单击小组件可导出诊断报告。",
                "\n\nBasic mode is still available. Shift+right-click the widget to export diagnostics."));
        }
    }
}
