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
            if (Host.SameUser(null) || Host.SameUser(" ") || Host.SameUser(new string('x', 600)) || !Host.SameUser(Host.Sid))
                throw new Exception("Invalid principal handling");
            dynamic definition = Deployment.Definition(Host.Scheduler());
            if (!Host.MatchesDefinition(definition) || (bool)definition.Settings.WakeToRun ||
                !(bool)definition.Settings.AllowDemandStart || (int)definition.Settings.MultipleInstances != 2)
                throw new Exception("Definition mismatch");
            Console.WriteLine("PASS interactive, on-demand, no trigger, no wake, one instance");
            definition.Settings.ExecutionTimeLimit = "PT1H";
            if (Host.MatchesDefinition(definition)) throw new Exception("Unexpected time limit");
            definition.Settings.ExecutionTimeLimit = "PT0S";
            definition.Settings.StopIfGoingOnBatteries = true;
            if (Host.MatchesDefinition(definition)) throw new Exception("Unexpected battery stop");
            definition.Settings.StopIfGoingOnBatteries = false;
            definition.Settings.WakeToRun = true;
            if (Host.MatchesDefinition(definition)) throw new Exception("Unexpected WakeToRun");
            definition.Settings.WakeToRun = false;
            definition.Settings.MultipleInstances = 0;
            if (Host.MatchesDefinition(definition)) throw new Exception("Unexpected MultipleInstances");
            definition.Settings.MultipleInstances = 2;
            definition.Settings.AllowDemandStart = false;
            if (Host.MatchesDefinition(definition)) throw new Exception("Unexpected AllowDemandStart");
            definition.Settings.AllowDemandStart = true;
            definition.Settings.StartWhenAvailable = true;
            if (Host.MatchesDefinition(definition)) throw new Exception("Unexpected StartWhenAvailable");
            definition.Settings.StartWhenAvailable = false;
            if (!Host.MatchesDefinition(definition)) throw new Exception("Settings not restored");
            Console.WriteLine("PASS changed scheduling settings rejected");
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
