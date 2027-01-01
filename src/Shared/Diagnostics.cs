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
            @"\A(?:CPU Package|Package|Core \((?:Tctl/Tdie|Tdie|SVI[23] TFN)\)|CPU (?:P-|E-)?Core(?: #?\d{1,2})?(?: VID)?|Core #?\d{1,2}(?: VID)?|CPU Cores|Core Max|CPU VDDCR_VDD Voltage \(SVI3 TFN\)|CPU Core Voltage|(?:CPU )?VCore(?: Voltage)?|CPU Voltage \(VCore\)|Core VID|VID|VRM Input Voltage|GPU|GPU Core(?: Voltage)?|(?:(?:Left|Right|Mid|Middle|Centre|Center) )?(?:CPU|SYS|System|Case|CHA|Chassis|AIO|W|GPU|PSU|SSD|AUX|MEM|MEMORY|RAM|DIMM)?[ _-]?(?:Fan|OPT|Pump)\+?(?: Speed)?(?:[ _-]?#?\d{1,2})?(?: \(RPM\)| RPM)?|Voltage #\d{1,2})(?: \((?:Left|Right|Center|Mid|mV|V)\))?\z",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        public static string SafeName(string value)
        {
            return value != null && value.Length <= 64 && (Label.IsMatch(value) || Rail.IsMatch(value)) ? value : "[unlisted]";
        }
        static readonly Regex Rail = new Regex(
            @"\A(?:VDDCR(?: SoC)?|VDD Misc|(?:CPU[ _-]?)?(?:VCCCORE|Vcore)[ _-]?Sense|Vcore \(Sense\)|VR VOUT(?: \((?:CPU )?Vcore\))?|CPU Vcore VR VOUT|Vcore \(VR VOUT\)|Actual VRM Core Input Voltage|(?:P|E)-Core #?\d{1,3})(?: \((?:mV|V)\))?\z",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        [ThreadStatic] static StringBuilder capture;
        [ThreadStatic] static StringBuilder summary;
        [ThreadStatic] static string history;
        [ThreadStatic] static bool captureFull, summaryFull;
        public static bool Active { get { return capture != null; } }
        public static void Begin()
        {
            captureFull = summaryFull = false;
            history = null;
            capture = new StringBuilder();
            summary = new StringBuilder().AppendLine("[Fan diagnostics v2]");
        }

        // Keep source summaries even if a machine exposes hundreds of raw sensors.
        static void Line(StringBuilder target, string text, int limit)
        {
            if (target == null || (target == capture ? captureFull : summaryFull)) return;
            if (text.Length + 2 > limit - target.Length)
            {
                target.AppendLine("[truncated]");
                if (target == capture) captureFull = true;
                else summaryFull = true;
                return;
            }
            target.AppendLine(text);
        }
        public static void Summary(string text) { Line(summary, text, 4000); }
        public static void Note(string text) { Line(capture, text, 19000); }
        public static void History(string text)
        {
            if (Active && text != null && text.Length <= 7000) history = text;
        }

        public static void Raw(string origin, string name, double value, string unit, string reason)
        {
            if (!Active || captureFull) return;
            Note(origin + " | " + SafeName(name) + " | " + value.ToString("G9", CultureInfo.InvariantCulture) +
                " " + unit + " | " + reason);
        }

        // A Fan sensor is distinct from a PWM/Control value. Only trace what the
        // current provider update already exposed. Never supply these values to the live frame.
        public static void ObservedFan(string source, int index, string name, double? value, bool fresh)
        {
            if (!Active) return;
            double rpm = value ?? double.NaN;
            string reason = !value.HasValue ? "missing" : !fresh ? "no fresh sample" :
                !(rpm >= 0 && rpm < 30000) ? "invalid" : "candidate";
            Raw(source + ".Fan." + index.ToString(CultureInfo.InvariantCulture), name, rpm, "rpm",
                reason + "; diagnostic only");
        }

        public static string Finish()
        {
            var result = summary.Append(history).Append(capture.ToString());
            history = null;
            capture = summary = null;
            result.AppendLine("[Host events UTC]").Append(Events());
            // 32 KiB mapping minus the v1 header. The channel uses ASCII.
            if (result.Length > 32768 - 16)
            {
                result.Length = 32768 - 32;
                result.Append("\r\n[truncated]");
            }
            return result.ToString();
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
