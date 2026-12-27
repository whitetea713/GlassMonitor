using System;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Security.AccessControl;
using System.Threading;

namespace GlassMonitor
{
    // Exactly one publisher per channel. Never open an existing mapping for writing.
    internal sealed class SensorPublisher : IDisposable
    {
        readonly SensorChannel channel;
        readonly Mutex gate;
        readonly MemoryMappedFile map;

        public SensorPublisher(SensorChannel channel)
        {
            this.channel = channel;
            var mutexAcl = new MutexSecurity();
            mutexAcl.SetAccessRuleProtection(true, false);
            mutexAcl.AddAccessRule(new MutexAccessRule(channel.Owner, MutexRights.Synchronize | MutexRights.Modify, AccessControlType.Allow));
            bool created;
            gate = new Mutex(false, channel.Gate, out created, mutexAcl);
            try
            {
                if (!created) throw new IOException("Channel is already in use.");
                var acl = new MemoryMappedFileSecurity();
                acl.SetAccessRuleProtection(true, false);
                acl.AddAccessRule(new AccessRule<MemoryMappedFileRights>(channel.Owner,
                    MemoryMappedFileRights.Read, AccessControlType.Allow));
                map = MemoryMappedFile.CreateNew(channel.Name, SensorProtocol.Capacity,
                    MemoryMappedFileAccess.ReadWrite, MemoryMappedFileOptions.None, acl, HandleInheritability.None);
            }
            catch
            {
                gate.Dispose();
                throw;
            }
        }

        public void Publish(DateTime utc, params SensorEntry[] entries)
        {
            byte[] bytes = SensorProtocol.Encode(utc, channel.Simulated, entries);
            try
            {
                if (!gate.WaitOne(100)) throw new TimeoutException("Channel busy.");
            }
            catch (AbandonedMutexException) { /* We now own the mutex. */ }
            try
            {
                using (var view = map.CreateViewAccessor(0, SensorProtocol.Capacity, MemoryMappedFileAccess.Write))
                {
                    // A partially written frame never carries a committed magic number.
                    view.Write(0, 0u);
                    view.WriteArray(4, bytes, 4, bytes.Length - 4);
                    view.Write(0, SensorProtocol.Magic);
                }
            }
            finally { gate.ReleaseMutex(); }
        }

        public void Dispose()
        {
            map.Dispose();
            gate.Dispose();
        }
    }
}
