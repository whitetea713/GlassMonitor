using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using Host = GlassMonitor.HostInstallation;

[assembly: AssemblyTitle("Glass Monitor · Enhanced Setup")]
[assembly: AssemblyVersion("0.3.0.0")]
[assembly: AssemblyFileVersion("0.3.0.0")]
[assembly: AssemblyInformationalVersion("0.3.0")]

namespace GlassMonitor
{
    internal static class Setup
    {
        const string Title = "Glass Monitor · 增强采集";
        [STAThread]
        static int Main(string[] args)
        {
            try
            {
                if (args.Length == 2 && args[1] == Host.Sid)
                {
                    if (args[0] == "--install") Deployment.Install();
                    else if (args[0] == "--remove") Deployment.Remove();
                    else return 2;
                    return 0;
                }
                if (args.Length != 0)
                    throw new InvalidOperationException("请使用当前登录账户授权，不支持切换到其他管理员账户。");

                bool remove = Directory.Exists(Host.Folder);
                string message = remove
                    ? "移除当前用户的增强采集器和专用任务？\n请先退出卡片。个人配置、登录启动选项及驱动均会保留。"
                    : "启用硬件增强采集？\n将安装到 Program Files 并为当前账户创建一个按需运行的高权限任务。仅支持本账户管理员授权，不会安装驱动或打开登录启动。";
                if (MessageBox.Show(message, Title, MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                    MessageBoxDefaultButton.Button2) != DialogResult.Yes) return 0;
                var request = new ProcessStartInfo(Assembly.GetExecutingAssembly().Location,
                    (remove ? "--remove " : "--install ") + Host.Sid)
                {
                    Verb = "runas", UseShellExecute = true, WorkingDirectory = Environment.SystemDirectory
                };
                using (var child = Process.Start(request))
                {
                    child.WaitForExit();
                    if (child.ExitCode != 0) return child.ExitCode;
                }
                MessageBox.Show(remove ? "增强采集已移除。再次启动卡片将使用基础模式。" :
                    "已启用。请重新打开本目录中的 GlassMonitor.exe。再次运行此工具可移除增强采集。", Title);
                return 0;
            }
            catch (Win32Exception e)
            {
                if (e.NativeErrorCode != 1223) MessageBox.Show(e.Message, Title);
                return 1;
            }
            catch (Exception e)
            {
                MessageBox.Show(e.Message, Title, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }
    }
}
