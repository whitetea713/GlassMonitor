// Compiled only for the explicit, temporary UAC integration test.
#if ACCEPTANCE
using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Principal;
using System.Threading;
using GlassMonitor;
using Host = GlassMonitor.HostInstallation;

class DeploymentAcceptance
{
    static string Signal(string name) { return @"Local\" + Host.Name + "." + name; }

    static int Elevated()
    {
        using (var ready = EventWaitHandle.OpenExisting(Signal("Ready")))
        using (var recycle = EventWaitHandle.OpenExisting(Signal("Recycle")))
        using (var done = EventWaitHandle.OpenExisting(Signal("Done")))
        {
            // Simulate interrupted cleanup only on this test's own newly created resources.
            if (Deployment.HasInstallation()) return 12;
            Deployment.Install();
            try
            {
                dynamic root = Host.Scheduler().GetFolder("\\");
                root.DeleteTask(Host.Name, 0);
                if (!Deployment.HasInstallation()) return 13;
                Deployment.Remove();
                if (Deployment.HasInstallation()) return 14;
                Deployment.Install();
                foreach (string file in Directory.GetFiles(Host.Folder))
                {
                    string payload = "payload." + Path.GetFileName(file);
                    if (Assembly.GetExecutingAssembly().GetManifestResourceInfo(payload) == null) return 15;
                    File.Delete(file);
                }
                Directory.Delete(Host.Folder, false);
                if (!Deployment.HasInstallation()) return 16;
                Deployment.Remove();
                if (Deployment.HasInstallation()) return 17;
            }
            finally { if (Deployment.HasInstallation()) Deployment.Remove(); }

            Deployment.Install();
            try
            {
                dynamic task = Host.Scheduler().GetFolder("\\").GetTask(Host.Name);
                if (!Host.MatchesDefinition(task.Definition)) return 11;
                ready.Set();
                if (WaitHandle.WaitAny(new WaitHandle[]{done, recycle}, 40000) == 1)
                {
                    // Stop only the temporary task created above, to test actual recovery.
                    task.Stop(0);
                    done.WaitOne(40000);
                }
            }
            finally
            {
                for (int i = 0; ; i++)
                {
                    try { Deployment.Remove(); break; }
                    catch (IOException) { if (i == 20) throw; Thread.Sleep(1000); }
                }
            }
        }
        return 0;
    }

    static void Read(EnhancedClient client, bool restart)
    {
        var timer = Stopwatch.StartNew();
        bool offline = !restart;
        LinkState last = LinkState.Denied;
        while (timer.ElapsedMilliseconds < 30000)
        {
            var frame = client.Collect(DateTime.UtcNow);
            if (frame.State != last) Console.WriteLine("{0}ms {1}", timer.ElapsedMilliseconds, frame.State);
            last = frame.State;
            if (last == LinkState.Offline) offline = true;
            if (last == LinkState.Ready && offline)
            {
                foreach (var entry in frame.Entries)
                    Console.WriteLine("{0} {1} {2:F2}", entry.Metric, entry.Reading.Status, entry.Reading.Value);
                return;
            }
            Thread.Sleep(250);
        }
        throw new TimeoutException("No managed frame");
    }

    static int Main(string[] args)
    {
        try
        {
            bool admin = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
            if (admin && args.Length == 2 && args[0] == "--test" && args[1] == Host.Sid) return Elevated();
            if (admin || args.Length != 0 || Directory.Exists(Host.Folder) ||
                new SensorReader().Collect(DateTime.UtcNow).State != LinkState.Offline)
                throw new Exception("Test needs an ordinary user and unused resources");
            using (var ready = new EventWaitHandle(false, EventResetMode.ManualReset, Signal("Ready")))
            using (var recycle = new EventWaitHandle(false, EventResetMode.ManualReset, Signal("Recycle")))
            using (var done = new EventWaitHandle(false, EventResetMode.ManualReset, Signal("Done")))
            using (var helper = Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, "--test " + Host.Sid)
                { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden, WorkingDirectory = Environment.SystemDirectory }))
            {
                try
                {
                    while (!ready.WaitOne(250)) if (helper.HasExited) throw new Exception("Install failed " + helper.ExitCode);
                    Console.WriteLine("PASS directory-only, task-only recovery and isolated install");
                    try
                    {
                        using (File.Open(Host.Image, FileMode.Open, FileAccess.Write)) { }
                        throw new Exception("Host unexpectedly writable");
                    }
                    catch (UnauthorizedAccessException) { Console.WriteLine("PASS host protected"); }
                    using (var client = EnhancedClient.Open())
                    {
                        if (client == null) throw new Exception("Enhanced client disabled");
                        Read(client, false);
                        recycle.Set();
                        Read(client, true);
                    }
                    var reader = new SensorReader();
                    for (int i = 0; i < 60 && reader.Collect(DateTime.UtcNow).State != LinkState.Offline; i++)
                        Thread.Sleep(200);
                    if (reader.Collect(DateTime.UtcNow).State != LinkState.Offline) throw new Exception("Host did not exit");
                    Console.WriteLine("PASS session stop and restart");
                }
                finally
                {
                    done.Set();
                    if (!helper.WaitForExit(35000) || helper.ExitCode != 0 || Directory.Exists(Host.Folder))
                        throw new Exception("Check test cleanup");
                }
            }
            Console.WriteLine("PASS removed temporary task and files");
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e);
            return e.HResult == 0 ? 1 : e.HResult;
        }
    }
}
#endif
