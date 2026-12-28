using System;
using System.Diagnostics;
using System.IO;
using System.Security.Principal;

namespace GlassMonitor
{
    // The scheduler action is never supplied by a profile, command line, or IPC client.
    internal static class HostInstallation
    {
#if ACCEPTANCE
        const string Prefix = "GlassMonitor.TestHost.v1.";
#else
        const string Prefix = "GlassMonitor.SensorHost.v1.";
#endif
        public static readonly string Sid = CurrentSid();
        public static readonly string Name = Prefix + Sid;
        public static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Name);
        public static readonly string Image = Path.Combine(Folder, "SensorHost.exe");
        public const string Arguments = "--managed";

        static string CurrentSid()
        {
            using (var user = WindowsIdentity.GetCurrent()) return user.User.Value;
        }

        public static dynamic Scheduler()
        {
            dynamic service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", true));
            service.Connect();
            return service;
        }

        internal static bool SameUser(string account)
        {
            if (string.IsNullOrWhiteSpace(account)) return false;
            if (account == Sid) return true;
            try { return new NTAccount(account).Translate(typeof(SecurityIdentifier)).Value == Sid; }
            catch (IdentityNotMappedException) { return false; }
            catch (ArgumentException) { return false; }
            catch (SystemException) { return false; }
        }

        public static bool MatchesDefinition(dynamic definition)
        {
            if ((string)definition.RegistrationInfo.Description != Name ||
                (int)definition.Actions.Count != 1 || (int)definition.Triggers.Count != 0 ||
                (int)definition.Principal.LogonType != 3 || (int)definition.Principal.RunLevel != 1) return false;
            if ((bool)definition.Settings.DisallowStartIfOnBatteries || (bool)definition.Settings.StopIfGoingOnBatteries ||
                (string)definition.Settings.ExecutionTimeLimit != "PT0S" || !(bool)definition.Settings.AllowDemandStart || (bool)definition.Settings.WakeToRun ||
                (bool)definition.Settings.StartWhenAvailable || (int)definition.Settings.MultipleInstances != 2)
                return false;
            string account = definition.Principal.UserId;
            if (!SameUser(account)) return false;
            dynamic action = definition.Actions[1];
            return (int)action.Type == 0 && (string)action.Path == Image &&
                   (string)action.WorkingDirectory == Folder && (string)action.Arguments == Arguments;
        }

        internal static bool Available()
        {
            if (!File.Exists(Image)) return false;
            try
            {
                dynamic task = Scheduler().GetFolder("\\").GetTask(Name);
                return (bool)task.Enabled && MatchesDefinition(task.Definition);
            }
            catch (Exception e) { Trace.WriteLine(e.Message); return false; }
        }

        public static void RequestStart()
        {
            dynamic task = Scheduler().GetFolder("\\").GetTask(Name);
            if (!MatchesDefinition(task.Definition) || (int)task.State != 3) return; // Ready only, never stop another instance.
            using (var process = Process.GetCurrentProcess())
                task.RunEx(null, 4, process.SessionId, null);
        }
    }
}
