using System;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace GlassMonitor
{
    internal sealed class EnhancedClient : IDisposable
    {
        readonly SensorReader reader = new SensorReader();
        readonly EventWaitHandle pulse;
        readonly Action requestStart;
        EventWaitHandle gpu;
        int device = -1;

        public void SelectGpu(int pci)
        {
            if (pci == device) return;
            if (gpu != null) { gpu.Dispose(); gpu = null; }
            device = -1;
            if (pci < 0 || closed) return;
            try
            {
                gpu = new EventWaitHandle(true, EventResetMode.ManualReset, new SensorChannel(Guid.Empty).Gpu(pci));
                device = pci;
            }
            catch (Exception e) { Trace.WriteLine(e.Message); }
        }
        readonly Stopwatch clock = Stopwatch.StartNew();
        internal readonly RetrySchedule Retry = new RetrySchedule();
        int pending;
        volatile bool closed;
        long offlineSince = -1;
        internal volatile int StartError;
        internal bool ConnectionDelayed { get { return offlineSince >= 0 && clock.ElapsedMilliseconds - offlineSince >= 20000; } }

        internal static EnhancedClient Open(bool? enabled = null)
        {
            try
            {
                bool manual = Array.IndexOf(Environment.GetCommandLineArgs(), "--enhanced") >= 0;
                bool bundle = File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "enhanced.flag"));
                if (!(enabled ?? (manual || bundle))) return null;
                if (File.Exists(HostInstallation.Image)) return new EnhancedClient(HostInstallation.RequestStart);
                return manual ? new EnhancedClient(null) : null;
            }
            catch (Exception) { return null; } // A missing/unusable optional helper must not block startup.
        }

        internal EnhancedClient(Action start)
        {
            requestStart = start;
            if (start != null)
                pulse = new EventWaitHandle(false, EventResetMode.AutoReset, new SensorChannel(Guid.Empty).Pulse);
        }

        public SensorSnapshot Collect(DateTime now)
        {
            if (pulse != null) pulse.Set();
            var snapshot = reader.CollectLive();
            if (snapshot.State != LinkState.Offline) { offlineSince = -1; StartError = 0; }
            else if (offlineSince < 0) offlineSince = clock.ElapsedMilliseconds;
            if (pulse != null && !closed && Retry.Due(snapshot.State, clock.ElapsedMilliseconds) &&
                Interlocked.CompareExchange(ref pending, 1, 0) == 0)
            {
                ThreadPool.QueueUserWorkItem(delegate
                {
                    try { if (!closed) requestStart(); StartError = 0; }
                    catch (Exception e)
                    {
                        int code = UiLanguage.ErrorCode(e);
                        StartError = code;
                        Diagnostics.Fault("host-start HRESULT=0x" + code.ToString("X8"));
                        Trace.WriteLine(e.Message);
                    }
                    finally { Interlocked.Exchange(ref pending, 0); }
                });
            }
            return snapshot;
        }

        public void Dispose()
        {
            closed = true;
            SelectGpu(-1);
            if (pulse != null) pulse.Dispose();
        }
    }

    internal sealed class RetrySchedule
    {
        long next, healthySince = -1;
        int delay = 5000;

        public bool Due(LinkState state, long now)
        {
            if (state == LinkState.Ready)
            {
                if (healthySince < 0) healthySince = now;
                if (now - healthySince >= 30000) { delay = 5000; next = 0; }
                return false;
            }
            if (state != LinkState.Offline) return false;
            healthySince = -1;
            if (now < next) return false;
            next = now + delay;
            delay = Math.Min(delay * 2, 60000);
            return true;
        }
    }
}
