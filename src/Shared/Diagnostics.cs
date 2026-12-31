using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Security.AccessControl;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace GlassMonitor
{
    // Only constant stage names and numeric error codes. Never retain exception messages.
    internal static class Diagnostics
    {
        static readonly Queue<string> recent = new Queue<string>(16);
        public static void Fault(string stage, Exception error = null)
        {
            lock (recent)
            {
                if (recent.Count == 16) recent.Dequeue();
                recent.Enqueue(DateTime.UtcNow.ToString("HH:mm:ss", CultureInfo.InvariantCulture) + " " + stage +
                    (error == null ? "" : " HRESULT=0x" + error.HResult.ToString("X8")));
            }
        }

        public static string Events()
        {
            lock (recent) return recent.Count == 0 ? "none" : string.Join("\r\n", recent.ToArray());
        }

        // Names from WMI and vendor tools can include arbitrary user-entered text.
        static readonly Regex Label = new Regex(
            @"\A(?:CPU Package|Package|Core \((?:Tctl/Tdie|Tdie|SVI2 TFN)\)|CPU (?:P-|E-)?Core(?: #?\d{1,2})?(?: VID)?|Core #?\d{1,2}(?: VID)?|CPU Cores|Core Max|CPU Core Voltage|CPU VCore|VCore|Core VID|VID|VRM Input Voltage|GPU Core(?: Voltage)?|(?:CPU|SYS|System|Case|CHA|Chassis|AIO|W|GPU)?[ _-]?(?:Fan|OPT|Pump)\+?(?: Speed)?(?:[ _-]?#?\d{1,2})?(?: \(RPM\))?|Voltage #\d{1,2})(?: \(mV\))?\z",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        public static string SafeName(string value)
        {
            return value != null && value.Length <= 64 && Label.IsMatch(value) ? value : "[unlisted]";
        }

        [ThreadStatic] static StringBuilder capture;
        public static bool Active { get { return capture != null; } }
        public static void Begin() { capture = new StringBuilder(); }
        public static void Note(string text)
        {
            if (capture == null || capture.Length >= 24000) return;
            capture.AppendLine(text);
            if (capture.Length >= 24000) capture.AppendLine("[truncated]");
        }

        public static void Raw(string origin, string name, double value, string unit, string reason)
        {
            if (!Active || capture.Length >= 24000) return;
            Note(origin + " | " + SafeName(name) + " | " + value.ToString("G9", CultureInfo.InvariantCulture) +
                " " + unit + " | " + reason);
        }

        public static string Finish()
        {
            var result = capture;
            capture = null;
            return result.ToString() + "[Host events UTC]\r\n" + Events();
        }
    }

    // Independent of the v1 live frame. The unelevated client signals one normal
    // sample. Only the host creates/writes the response, never a file or client path.
    internal sealed class DiagnosticChannel : IDisposable
    {
        const int Capacity = 32768, Header = 16, Magic = 0x31444D47;
        readonly SensorChannel channel;
        readonly string request, reply;
        MemoryMappedFile response;
        readonly Stopwatch lifetime = new Stopwatch();

        public DiagnosticChannel(SensorChannel channel)
        {
            this.channel = channel;
            request = channel.Name + ".Diagnostic1.Request";
            reply = channel.Name + ".Diagnostic1.Response";
        }

        public void CheckRequest()
        {
            try
            {
                if (response != null && lifetime.ElapsedMilliseconds >= 5000) Dispose();
                EventWaitHandle signal;
                if (!EventWaitHandle.TryOpenExisting(request, EventWaitHandleRights.Synchronize, out signal)) return;
                using (signal) if (!signal.WaitOne(0)) return;
                Dispose();
                Diagnostics.Begin();
            }
            catch (Exception e) { Diagnostics.Fault("diagnostic-request", e); }
        }

        public void Complete()
        {
            if (!Diagnostics.Active) return;
            try
            {
                var data = Encoding.ASCII.GetBytes(Diagnostics.Finish());
                if (data.Length > Capacity - Header) throw new InvalidDataException();
                var acl = new MemoryMappedFileSecurity();
                acl.SetAccessRuleProtection(true, false);
                acl.AddAccessRule(new AccessRule<MemoryMappedFileRights>(channel.Owner,
                    MemoryMappedFileRights.Read, AccessControlType.Allow));
                response = MemoryMappedFile.CreateNew(reply, Capacity, MemoryMappedFileAccess.ReadWrite,
                    MemoryMappedFileOptions.None, acl, HandleInheritability.None);
                lifetime.Restart();
                using (var view = response.CreateViewAccessor(0, Capacity, MemoryMappedFileAccess.Write))
                {
                    view.WriteArray(Header, data, 0, data.Length);
                    view.Write(4, data.Length);
                    view.Write(8, DateTime.UtcNow.Ticks);
                    view.Write(0, Magic);
                }
            }
            catch (Exception e) { Diagnostics.Fault("diagnostic-response", e); }
        }

        internal static string Decode(byte[] bytes, long start)
        {
            if (bytes.Length != Capacity || BitConverter.ToInt32(bytes, 0) != Magic) return null;
            int size = BitConverter.ToInt32(bytes, 4);
            long time = BitConverter.ToInt64(bytes, 8);
            if (time < start || time > DateTime.UtcNow.Ticks || size <= 0 || size > Capacity - Header) return null;
            for (int i = Header; i < Header + size; i++)
                if (bytes[i] != 10 && bytes[i] != 13 && (bytes[i] < 32 || bytes[i] > 126)) return null;
            return Encoding.ASCII.GetString(bytes, Header, size);
        }

        public string Request()
        {
            long start = DateTime.UtcNow.Ticks;
            bool created;
            using (var signal = new EventWaitHandle(true, EventResetMode.AutoReset, request, out created))
            {
                if (!created) return null;
                var wait = Stopwatch.StartNew();
                while (wait.ElapsedMilliseconds < 4000)
                {
                    Thread.Sleep(100);
                    try
                    {
                        using (var map = MemoryMappedFile.OpenExisting(reply, MemoryMappedFileRights.Read))
                        using (var view = map.CreateViewAccessor(0, Capacity, MemoryMappedFileAccess.Read))
                        {
                            var bytes = new byte[Capacity];
                            view.ReadArray(0, bytes, 0, bytes.Length);
                            string text = Decode(bytes, start);
                            if (text != null) return text;
                        }
                    }
                    catch (FileNotFoundException) { }
                }
                return null;
            }
        }

        public void Dispose()
        {
            if (response != null) response.Dispose();
            response = null;
        }
    }
}
