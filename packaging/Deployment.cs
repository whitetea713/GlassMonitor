using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using Host = GlassMonitor.HostInstallation;

namespace GlassMonitor
{
    internal sealed class DeploymentError : IOException
    {
        public DeploymentError(string zh, string en) : base(UiLanguage.Text(zh, en)) { }
    }

    internal static class Deployment
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool CreateDirectoryW(string path, IntPtr attributes);

        static string[] Payload()
        {
            var files = new List<string>();
            foreach (var name in Assembly.GetExecutingAssembly().GetManifestResourceNames())
            {
                if (!name.StartsWith("payload.", StringComparison.Ordinal)) continue;
                string file = name.Substring(8);
                if (Path.GetFileName(file) != file || (file != "SensorHost.exe" && !file.EndsWith(".dll")))
                    throw new DeploymentError("安装包中存在无效文件。", "The installer contains an invalid file.");
                files.Add(file);
            }
            if (!files.Contains("SensorHost.exe") || !files.Contains("LibreHardwareMonitorLib.dll"))
                throw new DeploymentError("安装包不完整。", "The installation package is incomplete.");
            return files.ToArray();
        }

        static void CheckUser()
        {
            using (var identity = WindowsIdentity.GetCurrent())
                if (!new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))
                    throw new DeploymentError("需要当前账户的管理员授权。", "Approve elevation with the current account.");
            if (!Path.IsPathRooted(Host.Folder) || !Environment.Is64BitProcess)
                throw new DeploymentError("需要 Windows x64。", "Windows x64 is required.");
        }

        internal static dynamic Definition(dynamic scheduler)
        {
            dynamic definition = scheduler.NewTask(0);
            definition.RegistrationInfo.Description = Host.Name;
            definition.Principal.UserId = Host.Sid;
            definition.Principal.LogonType = 3; // Interactive token only
            definition.Principal.RunLevel = 1;
            definition.Settings.AllowDemandStart = true;
            definition.Settings.StartWhenAvailable = false;
            definition.Settings.DisallowStartIfOnBatteries = false;
            definition.Settings.StopIfGoingOnBatteries = false;
            definition.Settings.MultipleInstances = 2; // IgnoreNew
            definition.Settings.ExecutionTimeLimit = "PT0S";
            definition.Settings.WakeToRun = false;
            dynamic action = definition.Actions.Create(0);
            action.Path = Host.Image;
            action.Arguments = Host.Arguments;
            action.WorkingDirectory = Host.Folder;
            return definition;
        }

        static void Register()
        {
            dynamic scheduler = Host.Scheduler();
            dynamic definition = Definition(scheduler);
            if (!Host.MatchesDefinition(definition)) throw new DeploymentError("任务定义不符，已停止。", "The task definition does not match. Setup has stopped.");
            string acl = "O:BAG:BAD:P(A;;FA;;;SY)(A;;FA;;;BA)(A;;GRGX;;;" + Host.Sid + ")";
            // TASK_CREATE | TASK_DONT_ADD_PRINCIPAL_ACE. Never replace an existing task.
            scheduler.GetFolder("\\").RegisterTaskDefinition(Host.Name, definition, 0x12, Host.Sid, null, 3, acl);
        }

        public static void Install()
        {
            CheckUser();
            var payload = Payload();
            if (!CreateDirectoryW(Host.Folder, IntPtr.Zero))
                throw new DeploymentError("无法创建专用目录。已有目录不会被覆盖。", "Could not create the installation folder. Existing folders will not be overwritten.");
            var written = new List<string>();
            try
            {
                var security = new DirectorySecurity();
                security.SetSecurityDescriptorSddlForm("O:BAG:BAD:P(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)(A;OICI;GRGX;;;BU)");
                Directory.SetAccessControl(Host.Folder, security);
                foreach (string file in payload)
                {
                    string path = Path.Combine(Host.Folder, file);
                    using (var src = Assembly.GetExecutingAssembly().GetManifestResourceStream("payload." + file))
                    using (var dst = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        written.Add(path);
                        src.CopyTo(dst);
                    }
                }
                Register();
            }
            catch
            {
                foreach (string path in written) File.Delete(path);
                Directory.Delete(Host.Folder, false);
                throw;
            }
        }

        public static void Remove()
        {
            CheckUser();
            var payload = Payload();
            var dir = new DirectoryInfo(Host.Folder);
            if ((dir.Attributes & FileAttributes.ReparsePoint) != 0 ||
                !dir.GetAccessControl().GetOwner(typeof(SecurityIdentifier)).Equals(
                    new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null)))
                throw new DeploymentError("目录所有者或类型不符，已停止。", "The folder owner or type does not match. Removal has stopped.");
            foreach (var item in dir.GetFileSystemInfos())
            {
                if ((item.Attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0 ||
                    Array.IndexOf(payload, item.Name) < 0)
                    throw new DeploymentError("发现其他文件，已停止。", "Unexpected files were found. Removal has stopped.");
                using (File.Open(item.FullName, FileMode.Open, FileAccess.Read, FileShare.None)) { }
            }
            dynamic root = Host.Scheduler().GetFolder("\\");
            dynamic task = root.GetTask(Host.Name);
            if (!Host.MatchesDefinition(task.Definition)) throw new DeploymentError("任务定义不符，已停止。", "The task definition does not match. Setup has stopped.");
            if ((int)task.State != 3 && (int)task.State != 1)
                throw new DeploymentError("请退出增强版，稍后重试。", "Quit Glass Monitor and try again in a few seconds.");
            root.DeleteTask(Host.Name, 0);
            foreach (var file in payload) File.Delete(Path.Combine(Host.Folder, file));
            Directory.Delete(Host.Folder, false);
        }
    }
}
