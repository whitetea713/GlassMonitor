using System;
using System.Diagnostics;
using System.Security.AccessControl;
using System.Threading;

namespace GlassMonitor
{
    // Open only for each check. Holding a client handle would hide a crashed UI.
    internal sealed class ClientLease
    {
        readonly string name = new SensorChannel(Guid.Empty).Pulse;
        readonly Stopwatch age = Stopwatch.StartNew();
        bool seen;

        public bool Alive()
        {
            EventWaitHandle pulse;
            if (!EventWaitHandle.TryOpenExisting(name, EventWaitHandleRights.Synchronize, out pulse))
                return false;
            using (pulse)
            {
                if (pulse.WaitOne(0)) { age.Restart(); seen = true; }
                return seen && age.ElapsedMilliseconds < 12000;
            }
        }
    }
}
