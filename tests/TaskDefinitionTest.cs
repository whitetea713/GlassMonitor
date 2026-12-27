using System;
using System.Security.Principal;
using GlassMonitor;
using Host = GlassMonitor.HostInstallation;

class TaskDefinitionTest
{
    static int Main()
    {
        try
        {
            if (new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator))
                throw new Exception("Use ordinary permissions");
            dynamic definition = Deployment.Definition(Host.Scheduler());
            if (!Host.MatchesDefinition(definition) || (bool)definition.Settings.WakeToRun ||
                !(bool)definition.Settings.AllowDemandStart || (int)definition.Settings.MultipleInstances != 2)
                throw new Exception("Definition mismatch");
            Console.WriteLine("PASS interactive, on-demand, no trigger, no wake, one instance");
            definition.Actions[1].Arguments = "--other";
            if (Host.MatchesDefinition(definition)) throw new Exception("Untrusted arguments");
            definition.Actions[1].Arguments = Host.Arguments;
            definition.Actions[1].Path = Environment.SystemDirectory;
            if (Host.MatchesDefinition(definition)) throw new Exception("Untrusted executable");
            Console.WriteLine("PASS changed path and arguments rejected");
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
    }
}
