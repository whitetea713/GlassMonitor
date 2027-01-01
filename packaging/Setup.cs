using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using System.Threading;
using Host = GlassMonitor.HostInstallation;

[assembly: System.Runtime.InteropServices.DefaultDllImportSearchPaths(System.Runtime.InteropServices.DllImportSearchPath.System32)]
[assembly: AssemblyTitle("Glass Monitor · Enhanced Setup")]
[assembly: AssemblyVersion("0.5.4.0")]
[assembly: AssemblyFileVersion("0.5.4.0")]
[assembly: AssemblyInformationalVersion("0.5.4")]

namespace GlassMonitor
{
    internal static class Setup
    {
        static string Title { get { return "Glass Monitor · " + UiLanguage.Sensors; } }

        static string Prompt(bool remove)
        {
            return remove ? UiLanguage.Text(
                "移除当前用户的增强采集器和专用任务？\n请先退出卡片。个人配置、登录启动选项及驱动均会保留。",
                "Remove the sensor host and its scheduled task for this account?\nQuit Glass Monitor first. Your settings, login preference and drivers will be kept.")
                : UiLanguage.Text(
                "启用硬件增强采集？\n将安装到 Program Files 并为当前账户创建一个按需运行的高权限任务。仅支持本账户管理员授权，不会安装驱动或打开登录启动。",
                "Enable Enhanced Sensors?\nSetup installs the sensor host in Program Files and creates an elevated, on-demand task for this account. Approve with this account only. No drivers will be installed and startup at login will not be enabled.");
        }

        static string Success(bool remove)
        {
            return remove ? UiLanguage.Text("增强采集已移除。再次启动卡片将使用基础模式。",
                "Enhanced Sensors removed. The widget will use basic mode the next time it starts.")
                : UiLanguage.Text("已启用。请重新打开本目录中的 GlassMonitor.exe。再次运行此工具可移除增强采集。",
                "Enhanced Sensors installed. Reopen GlassMonitor.exe in this folder. Run this tool again to remove the sensor host.");
        }

        // Advisory only. Deployment.Update independently validates the protected installation.
        static bool OlderHost()
        {
            if (!File.Exists(Host.Image)) return false;
            var info = FileVersionInfo.GetVersionInfo(Host.Image);
            var version = new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart, info.FilePrivatePart);
            return version > new Version(0, 0, 0, 0) && version < Assembly.GetExecutingAssembly().GetName().Version;
        }

        // Only the interactive enable flow may request a driver. Existing unattended
        // host deployment, update and removal commands retain their original behavior.
        static string SelectedAction(string action, DialogResult choice)
        {
            if (action != "--install" && action != "--repair" && action != "--driver") return null;
            if (choice == DialogResult.Yes) return action == "--driver" ? action : action + "-with-driver";
            if (choice == DialogResult.No) return action == "--driver" ? "" : action;
            return null;
        }

        [STAThread]
        static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            try
            {
                // The privileged child accepts only a fixed language code, never a settings path.
                if (args.Length == 3)
                {
                    if (args[2] != UiLanguage.Chinese && args[2] != UiLanguage.English) return 2;
                    UiLanguage.Select(args[2]);
                }
                if ((args.Length == 2 || args.Length == 3) && args[1] == Host.Sid)
                {
                    if (args[0] == "--install") Deployment.Install();
                    else if (args[0] == "--update") Deployment.Update();
                    else if (args[0] == "--repair") { Deployment.Remove(); Deployment.Install(); }
                    else if (args[0] == "--remove") Deployment.Remove();
                    else if (args.Length == 3 && (args[0] == "--install-with-driver" ||
                        args[0] == "--repair-with-driver" || args[0] == "--driver"))
                    {
                        if (args[0] == "--repair-with-driver") Deployment.Remove();
                        if (args[0] != "--driver") Deployment.Install();
                        else if (!Host.Available()) return 1;
                        PawnSetup.TryInstall(Title);
                    }
                    else return 2;
                    return 0;
                }
                bool enable = args.Length == 2 && args[0] == "--enable" &&
                    (args[1] == UiLanguage.Chinese || args[1] == UiLanguage.English);
                bool update = args.Length == 1 && args[0] == "--offer-update";
                bool uninstall = args.Length == 1 && args[0] == "--uninstall-host";
                if (!enable && !update && !uninstall && args.Length != 0)
                    throw new DeploymentError("请使用当前登录账户授权，不支持切换到其他管理员账户。",
                        "Approve with the current account. Using a different administrator account is not supported.");

                if (enable) UiLanguage.Select(args[1]);
                else UiLanguage.Load(Path.Combine(UiLanguage.SettingsDirectory(), "Glass.ini"));
                if (update && (!OlderHost() || !Host.Available())) return 0;
                bool present = Deployment.HasInstallation();
                bool hostReady = enable && Host.Available();
                var state = enable ? PawnSetup.Current() : PawnSetup.State.Unknown;
                bool offerDriver = enable && state == PawnSetup.State.Missing;
                string limited = enable && (state == PawnSetup.State.Unknown || state == PawnSetup.State.Present)
                    ? UiLanguage.Text("无法确认 PawnIO 正在运行。不会启动或覆盖已有驱动，部分读数可能不可用。",
                        "PawnIO could not be confirmed running. Existing drivers will not be started or replaced. Some readings may be unavailable.") : "";
                if (hostReady && !offerDriver)
                {
                    if (limited.Length != 0) LocalizedDialog.Show(limited, Title, showInTaskbar: true);
                    return 0;
                }
                if (uninstall && !present) return 0;
                bool remove = uninstall || (args.Length == 0 && present);
                string action = update ? "--update" : remove ? "--remove" : present ? "--repair" : "--install";
                string prompt = update ? UiLanguage.Text("同时更新已安装的增强采集器？需一次管理员授权。取消会保留原采集器。",
                    "Also update the existing sensor host? Requires elevation. Decline to keep the current host.") :
                    uninstall ? UiLanguage.Text("同时移除此账户共享的增强采集器和任务？其他便携副本也将失去增强读数。选择“否”取消卸载。驱动不受影响。",
                    "Remove the shared sensor host and task for this account? Other portable copies will lose enhanced readings. No cancels uninstall. Drivers are kept.") :
                    action == "--repair" ? UiLanguage.Text("增强组件不完整或任务不可用。验证后移除并重新安装？需要当前账户授权，不修改驱动。",
                    "The sensor host is incomplete or unavailable. Validate, remove and reinstall it with this account? Drivers will be left alone.") : Prompt(remove);
                if (limited.Length != 0) prompt += "\n\n" + limited;
                if (offerDriver)
                {
                    action = SelectedAction(hostReady ? "--driver" : action,
                        PawnSetup.Choose(Title, present && !hostReady, hostReady));
                    if (action == null) return 1;
                    if (action == "") return 0; // Skip the driver and use the existing host without UAC.
                }
                // Inno waits in a separate process. Let users recover a covered update prompt.
                else if (!LocalizedDialog.Show(prompt, Title, true, showInTaskbar: update)) return enable || uninstall ? 1 : 0;
                if (update || remove)
                    for (int i = 0; i < 15 && File.Exists(Host.Image); i++)
                    {
                        try { using (File.Open(Host.Image, FileMode.Open, FileAccess.Read, FileShare.None)) break; }
                        catch (IOException) { Thread.Sleep(500); }
                    }
                var request = new ProcessStartInfo(Assembly.GetExecutingAssembly().Location,
                    action + " " + Host.Sid + " " +
                    (UiLanguage.IsChinese ? UiLanguage.Chinese : UiLanguage.English))
                {
                    Verb = "runas", UseShellExecute = true, WorkingDirectory = Environment.SystemDirectory
                };
                using (var child = Process.Start(request))
                {
                    if (child == null) throw new DeploymentError("无法启动安装工具。", "Could not start setup.");
                    child.WaitForExit();
                    if (child.ExitCode != 0) return child.ExitCode;
                }
                if (args.Length == 0) LocalizedDialog.Show(Success(remove), Title);
                return 0;
            }
            catch (DeploymentError e)
            {
                LocalizedDialog.Show(e.Message, Title);
                return 1;
            }
            catch (Exception e)
            {
                var win32 = e as Win32Exception;
                if (win32 != null && win32.NativeErrorCode == 1223) return 1;
                int code = UiLanguage.ErrorCode(e);
                string message = code == unchecked((int)0x800711C7) || code == unchecked((int)0x800704EC)
                    ? UiLanguage.Text("Windows 策略阻止了增强组件操作。可继续使用基础模式，按住 Shift 右键点击卡片导出诊断报告。请勿关闭系统防护。",
                        "Windows policy blocked an Enhanced Sensors operation. Use basic mode and Shift+right-click the widget to export diagnostics. Keep Windows protections enabled.")
                    : code == unchecked((int)0x80070241) || code == unchecked((int)0xC0000428)
                    ? UiLanguage.Text("Windows 无法验证文件签名。请核对下载来源和 SHA-256，保留系统防护。基础模式仍可使用。",
                        "Windows could not verify a file signature. Check the source and SHA-256. Keep Windows protections enabled. Basic mode remains available.")
                    : e is UnauthorizedAccessException
                    ? UiLanguage.Text("访问被拒绝。请检查当前账户的管理员权限。", "Access denied. Check this account's administrator permissions.")
                    : e is IOException
                    ? UiLanguage.Text("无法访问安装文件。请退出卡片并稍后重试。", "Could not access the installation files. Quit Glass Monitor and try again.")
                    : UiLanguage.Text("无法完成操作。请检查安装包和任务计划程序。", "Setup could not finish. Check the package and Windows Task Scheduler.");
                LocalizedDialog.Show(UiLanguage.Error(message, e), Title);
                return 1;
            }
        }
    }
}
