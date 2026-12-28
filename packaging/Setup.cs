using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using Host = GlassMonitor.HostInstallation;

[assembly: System.Runtime.InteropServices.DefaultDllImportSearchPaths(System.Runtime.InteropServices.DllImportSearchPath.System32)]
[assembly: AssemblyTitle("Glass Monitor · Enhanced Setup")]
[assembly: AssemblyVersion("0.3.4.0")]
[assembly: AssemblyFileVersion("0.3.4.0")]
[assembly: AssemblyInformationalVersion("0.3.4")]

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
                    else if (args[0] == "--remove") Deployment.Remove();
                    else return 2;
                    return 0;
                }
                if (args.Length != 0)
                    throw new DeploymentError("请使用当前登录账户授权，不支持切换到其他管理员账户。",
                        "Approve with the current account. Using a different administrator account is not supported.");

                UiLanguage.Load(Path.Combine(UiLanguage.SettingsDirectory(), "Glass.ini"));
                bool remove = Deployment.HasInstallation();
                if (!LocalizedDialog.Show(Prompt(remove), Title, true)) return 0;
                var request = new ProcessStartInfo(Assembly.GetExecutingAssembly().Location,
                    (remove ? "--remove " : "--install ") + Host.Sid + " " +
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
                LocalizedDialog.Show(Success(remove), Title);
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
                string message = e is UnauthorizedAccessException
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
