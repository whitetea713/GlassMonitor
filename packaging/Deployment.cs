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
        static extern bool CreateDirectoryW(string path, ref SecurityAttributes attributes);

        [StructLayout(LayoutKind.Sequential)]
        struct SecurityAttributes
        {
            public int Length;
            public IntPtr Descriptor;
            public int Inherit;
        }

        static bool CreateProtectedFolder(string path)
        {
            var security = new DirectorySecurity();
            security.SetSecurityDescriptorSddlForm("O:BAG:BAD:P(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)(A;OICI;GRGX;;;BU)");
            var descriptor = GCHandle.Alloc(security.GetSecurityDescriptorBinaryForm(), GCHandleType.Pinned);
            try
            {
                var attributes = new SecurityAttributes {
                    Length = Marshal.SizeOf(typeof(SecurityAttributes)), Descriptor = descriptor.AddrOfPinnedObject()
                };
                return CreateDirectoryW(path, ref attributes);
            }
            finally { descriptor.Free(); }
        }

        static object FindTask(dynamic root)
        {
            try { return root.GetTask(Host.Name); }
            catch (FileNotFoundException) { return null; }
            catch (COMException e)
            {
                if (e.ErrorCode == unchecked((int)0x80070002)) return null;
                throw;
            }
        }

        internal static bool HasInstallation()
        {
            return Directory.Exists(Host.Folder) || FindTask(Host.Scheduler().GetFolder("\\")) != null;
        }

        static bool ProtectedTask(string sddl)
        {
            var acl = new RawSecurityDescriptor(sddl);
            if (acl.Owner == null || !acl.Owner.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid) ||
                acl.DiscretionaryAcl == null || (acl.ControlFlags & ControlFlags.DiscretionaryAclProtected) == 0)
                return false;
            foreach (GenericAce entry in acl.DiscretionaryAcl)
            {
                var ace = entry as CommonAce;
                if (ace == null || ace.AceQualifier != AceQualifier.AccessAllowed) return false;
                string sid = ace.SecurityIdentifier.Value;
                if (sid == "S-1-5-18" || sid == "S-1-5-32-544") continue;
                if (sid != Host.Sid || ((uint)ace.AccessMask & ~0xa01200a9u) != 0) return false;
            }
            return true;
        }

        static bool Protected(DirectoryInfo dir)
        {
            if ((dir.Attributes & FileAttributes.ReparsePoint) != 0) return false;
            var security = dir.GetAccessControl();
            var admin = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
            if (!security.AreAccessRulesProtected || !admin.Equals(security.GetOwner(typeof(SecurityIdentifier)))) return false;
            foreach (FileSystemAccessRule rule in security.GetAccessRules(true, true, typeof(SecurityIdentifier)))
            {
                if (rule.AccessControlType != AccessControlType.Allow || admin.Equals(rule.IdentityReference) ||
                    rule.IdentityReference.Value == "S-1-5-18") continue;
                // Allow only read/execute, including the generic inherit-only ACE.
                if (((uint)rule.FileSystemRights & ~0xa01200a9u) != 0) return false;
            }
            return true;
        }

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
            if (FindTask(Host.Scheduler().GetFolder("\\")) != null || !CreateProtectedFolder(Host.Folder))
                throw new DeploymentError("无法创建专用目录。已有目录不会被覆盖。", "Could not create the installation folder. Existing folders will not be overwritten.");
            var written = new List<string>();
            try
            {
                if (!Protected(new DirectoryInfo(Host.Folder)))
                    throw new DeploymentError("目录权限异常，安装已停止。", "Unexpected folder permissions. Installation stopped.");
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
                foreach (string path in written)
                    try { File.Delete(path); } catch (Exception e) { System.Diagnostics.Trace.WriteLine(e.Message); }
                try { Directory.Delete(Host.Folder, false); } catch (Exception e) { System.Diagnostics.Trace.WriteLine(e.Message); }
                throw;
            }
        }

        // Keep temporary installers out of the host payload. A failed cleanup must not
        // prevent a subsequent host upgrade or removal.
        internal static string CreateSetupFolder()
        {
            CheckUser();
            string path = Path.Combine(Path.GetDirectoryName(Host.Folder), "GlassMonitor.Setup." + Guid.NewGuid().ToString("N"));
            if (!CreateProtectedFolder(path) || !Protected(new DirectoryInfo(path)))
                throw new DeploymentError("无法创建受保护的安装目录。", "Could not create a protected setup folder.");
            return path;
        }

        // Never swap a partial set of new dependencies.
        static bool SamePayload(string file)
        {
            using (var hash = System.Security.Cryptography.SHA256.Create())
            using (var src = Assembly.GetExecutingAssembly().GetManifestResourceStream("payload." + file))
            using (var dst = File.OpenRead(Path.Combine(Host.Folder, file)))
                return Convert.ToBase64String(hash.ComputeHash(src)) == Convert.ToBase64String(hash.ComputeHash(dst));
        }

        public static void Update()
        {
            CheckUser();
            var dir = new DirectoryInfo(Host.Folder);
            dynamic task = Host.Scheduler().GetFolder("\\").GetTask(Host.Name);
            if (!Protected(dir) || !ProtectedTask((string)task.GetSecurityDescriptor(5)) ||
                !Host.MatchesDefinition(task.Definition) || (int)task.State != 3)
                throw new DeploymentError("请退出卡片并检查增强组件后重试。", "Quit the widget and check the sensor host before retrying.");
            var files = Payload();
            foreach (var item in dir.GetFileSystemInfos())
                if ((item.Attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0 ||
                    Array.IndexOf(files, item.Name) < 0)
                    throw new DeploymentError("发现其他文件，已停止。", "Unexpected files were found. Update stopped.");
            foreach (string file in files)
                if (file != "SensorHost.exe" && !SamePayload(file))
                    throw new DeploymentError("组件版本不兼容，请先用原安装器移除增强组件。", "Incompatible files. Remove the previous sensor host with its original setup first.");
            var old = AssemblyName.GetAssemblyName(Host.Image);
            if (old.Name != "SensorHost" || old.Version >= Assembly.GetExecutingAssembly().GetName().Version)
                throw new DeploymentError("原组件版本不匹配。", "Unexpected sensor host version.");
            string temp = Path.Combine(Host.Folder, Guid.NewGuid().ToString("N") + ".tmp");
            using (var src = Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.SensorHost.exe"))
            {
                try
                {
                    using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                        src.CopyTo(output);
                    File.Replace(temp, Host.Image, null);
                }
                finally { if (File.Exists(temp)) File.Delete(temp); }
            }
        }

        public static void Remove()
        {
            CheckUser();
            var payload = Payload();
            var dir = new DirectoryInfo(Host.Folder);
            bool present;
            try { File.GetAttributes(dir.FullName); present = true; }
            catch (DirectoryNotFoundException) { present = false; }
            catch (FileNotFoundException) { present = false; }
            if (present && !Protected(dir))
                throw new DeploymentError("目录所有者或类型不符，已停止。", "The folder owner or type does not match. Removal has stopped.");
            if (present) foreach (var item in dir.GetFileSystemInfos())
            {
                if ((item.Attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0 ||
                    Array.IndexOf(payload, item.Name) < 0)
                    throw new DeploymentError("发现其他文件，已停止。", "Unexpected files were found. Removal has stopped.");
                using (File.Open(item.FullName, FileMode.Open, FileAccess.Read, FileShare.None)) { }
            }
            dynamic root = Host.Scheduler().GetFolder("\\");
            dynamic task = FindTask(root);
            if (task != null)
            {
                if (!ProtectedTask((string)task.GetSecurityDescriptor(5)) || !Host.MatchesDefinition(task.Definition))
                    throw new DeploymentError("任务定义不符，已停止。", "The task definition does not match. Setup has stopped.");
                if ((int)task.State != 3 && (int)task.State != 1)
                    throw new DeploymentError("请退出增强版，稍后重试。", "Quit Glass Monitor and try again in a few seconds.");
                root.DeleteTask(Host.Name, 0);
            }
            if (!present) return;
            foreach (var file in payload) File.Delete(Path.Combine(Host.Folder, file));
            Directory.Delete(Host.Folder, false);
        }
    }
}
