using System;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Security.AccessControl;
using System.Threading;

namespace GlassMonitor
{
    // Each poll releases its handles so a dead publisher cannot leave a readable last frame.
    internal sealed class SensorReader : ICollector<SensorSnapshot>
    {
        readonly SensorChannel channel;

        public SensorReader() : this(Guid.Empty) { }
        internal SensorReader(Guid testId, bool hardwareProbe = false) { channel = new SensorChannel(testId, hardwareProbe); }

        public SensorSnapshot Collect(DateTime utc) { return Read(utc); }
        internal SensorSnapshot CollectLive() { return Read(null); }

        SensorSnapshot Read(DateTime? utc)
        {
            try
            {
                using (var gate = Mutex.OpenExisting(channel.Gate, MutexRights.Synchronize | MutexRights.Modify))
                {
                    try
                    {
                        if (!gate.WaitOne(0)) return new SensorSnapshot(LinkState.Busy);
                    }
                    catch (AbandonedMutexException)
                    {
                        gate.ReleaseMutex();
                        return new SensorSnapshot(LinkState.Offline);
                    }
                    try
                    {
                        using (var map = MemoryMappedFile.OpenExisting(channel.Name, MemoryMappedFileRights.Read))
                        using (var view = map.CreateViewAccessor(0, SensorProtocol.Capacity, MemoryMappedFileAccess.Read))
                        {
                            var bytes = new byte[SensorProtocol.Capacity];
                            if (view.ReadArray(0, bytes, 0, bytes.Length) != bytes.Length)
                                return new SensorSnapshot(LinkState.Invalid);
                            return SensorProtocol.Decode(bytes, channel.Simulated, utc ?? DateTime.UtcNow);
                        }
                    }
                    finally { gate.ReleaseMutex(); }
                }
            }
            catch (WaitHandleCannotBeOpenedException) { return new SensorSnapshot(LinkState.Offline); }
            catch (FileNotFoundException) { return new SensorSnapshot(LinkState.Offline); }
            catch (UnauthorizedAccessException) { return new SensorSnapshot(LinkState.Denied); }
            catch (IOException) { return new SensorSnapshot(LinkState.Invalid); }
            catch (ArgumentException) { return new SensorSnapshot(LinkState.Invalid); }
        }
    }
}
