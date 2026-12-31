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
        const string DriverSite = "https://pawnio.eu/";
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
            if (LocalizedDialog.Show(reason + UiLanguage.Text(
                "\n部分温度、功耗或风扇读数可能缺失。仍可继续使用。程序不会安装或启动驱动。\n\n打开 PawnIO 官网了解可选的签名驱动？选择“否”继续。",
                "\nSome temperatures, power or fan readings may be missing. You can continue. Glass Monitor will not install or start a driver.\n\nOpen the PawnIO website for information about the optional signed driver? Choose No to continue."),
                UiLanguage.Sensors, true)) Visit(DriverSite);
        }

        void GuideSensors()
        {
            if (installing || enhanced != null) return;
            if (!HostInstallation.Available())
            {
                BeginSetup();
                return;
            }
            DriverNotice(Driver());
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
                    if (LocalizedDialog.Show(UiLanguage.Text("缺少匹配的安装文件。请完整解压同一版本。打开官方下载页？",
                        "Matching setup files are missing. Extract the full release. Open the official download page?"), "Glass Monitor", true))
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
                        bool done = false;
                        try { using (child) { child.WaitForExit(); done = child.ExitCode == 0; } }
                        catch (Exception error) { Trace.WriteLine(error.Message); }
                        if (Dispatcher.HasShutdownStarted) return;
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            installing = false;
                            if (!IsLoaded) return;
                            if (done && portable && File.Exists(InstalledApp))
                            {
                                SwitchToInstalled = true;
                                Close();
                                return;
                            }
                            if (done && !portable && HostInstallation.Available())
                            {
                                DriverNotice(Driver());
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
                LocalizedDialog.Show(UiLanguage.Error(UiLanguage.Text("无法启动安装程序。", "Could not launch setup."), e));
            }
        }
    }
}
