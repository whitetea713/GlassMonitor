using System;
using System.Reflection;

[assembly: System.Runtime.InteropServices.DefaultDllImportSearchPaths(System.Runtime.InteropServices.DllImportSearchPath.System32)]
[assembly: AssemblyTitle("Glass Monitor SensorHost")]
[assembly: AssemblyVersion("0.4.5.102")]
[assembly: AssemblyFileVersion("0.4.5.102")]
[assembly: AssemblyInformationalVersion("0.4.6-preview.2")]

namespace GlassMonitor
{
    internal static class Program
    {
        // One static sample makes timeout behavior observable without any hardware provider.
        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length == 1 && args[0] == "--managed")
            {
                try
                {
                    var lease = new ClientLease();
                    if (!lease.Alive()) return 3;
                    return CpuProvider.Run(false, lease);
                }
                catch (Exception) { return 1; }
            }
#if MANAGED_ONLY
            // Release payload accepts only the scheduled task entry point.
            return 2;
#else
            if (args.Length == 1 && (args[0] == "--cpu" || args[0] == "--probe"))
            {
                try { return CpuProvider.Run(args[0] == "--probe"); }
                catch (Exception e) { Console.Error.WriteLine(e.Message); return 1; }
            }
            Guid id;
            if (args.Length == 2 && (args[0] == "--probe-hardware" || args[0] == "--soak-hardware") &&
                Guid.TryParseExact(args[1], "N", out id) && id != Guid.Empty)
            {
                try { return CpuProvider.Run(true, null, id, args[0] == "--soak-hardware"); }
                catch (Exception e) { Console.Error.WriteLine(e.Message); return 1; }
            }
            if (args.Length != 2 || args[0] != "--simulate" ||
                !Guid.TryParseExact(args[1], "N", out id) || id == Guid.Empty)
            {
                Console.Error.WriteLine("SensorHost --cpu | --probe | --probe-hardware <GUID> | --soak-hardware <GUID> | --simulate <32-character test GUID>");
                return 2;
            }

            try
            {
                using (var host = new SensorPublisher(new SensorChannel(id)))
                {
                    DateTime now = DateTime.UtcNow;
                    host.Publish(now,
                        new SensorEntry(Metric.CpuTemperature, 0, new Reading(51.5, Unit.Celsius, Source.Simulated, now)),
                        new SensorEntry(Metric.FanSpeed, 0, new Reading(0, Unit.Rpm, Source.Simulated, now)),
                        new SensorEntry(Metric.FanSpeed, 1, new Reading(double.NaN, Unit.Rpm, Source.Simulated, now)));
                    Console.WriteLine("READY");
                    Console.ReadLine(); // Enter or EOF ends the test. No commands are accepted.
                }
                return 0;
            }
            catch (Exception e)
            {
                Console.Error.WriteLine(e.Message);
                return 1;
            }
#endif
        }
    }
}
