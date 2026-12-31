using System;
using System.Diagnostics;
using System.Management;
using System.Reflection;
using System.Runtime.InteropServices;
using LibreHardwareMonitor.Hardware;

namespace GlassMonitor
{
    internal sealed class BoardProvider : IDisposable
    {
        readonly Computer computer;
        object asus;
        DateTime vendorRetry;
        long lastScan = -10000, retryChip;
        int failureDelay = 10000;
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly BoardRecovery recovery = new BoardRecovery();
        bool libre, open, avoidChip;

        public BoardProvider(Computer computer) { this.computer = computer; }

        void ScanMonitors(long now, int interval)
        {
            if (now - lastScan < interval) return;
            bool lhm = false, ohm = false, other = false;
            var processes = Process.GetProcesses();
            try
            {
                foreach (var process in processes)
                {
                    string name;
                    try { name = process.ProcessName; }
                    catch (InvalidOperationException) { continue; } // exited during enumeration
                    switch (name.ToUpperInvariant())
                    {
                        case "LIBREHARDWAREMONITOR": lhm = true; break;
                        case "OPENHARDWAREMONITOR": ohm = true; break;
                        case "HWINFO64": case "HWINFO32": case "HWMONITOR": case "HWMONITORPRO":
                        case "AIDA64": case "FANCONTROL": case "ARGUSMONITOR": other = true; break;
                    }
                }
            }
            finally { foreach (var process in processes) process.Dispose(); }
            libre = lhm;
            open = ohm;
            avoidChip = lhm || ohm || other;
            lastScan = now;
        }

        static bool ReadChip(IHardware hardware, BoardReadings result)
        {
            foreach (var s in hardware.Sensors)
                if (s.SensorType == SensorType.Voltage || s.SensorType == SensorType.Fan) s.ResetMin();
            hardware.Update();
            var sensors = hardware.Sensors;
            var sample = new ChipSample();
            foreach (var s in sensors)
                if (s.SensorType == SensorType.Voltage && s.Min.HasValue && s.Value.HasValue)
                    sample.Observe(s.Name, s.Value.Value);
            // Discard the entire corrupt chip sample, including spurious fan zeros.
            bool blocked = sample.Inaccessible;
            if (blocked) Diagnostics.Fault("board-saturated");
            foreach (var s in sensors)
            {
                if (s.SensorType != SensorType.Fan && s.SensorType != SensorType.Voltage) continue;
                if (Diagnostics.Active && (blocked || !s.Min.HasValue || !s.Value.HasValue))
                    Diagnostics.Raw("Board.LHM." + s.Index, s.Name, s.Value ?? float.NaN, s.SensorType.ToString(),
                        blocked ? "chip saturated; discarded" : !s.Value.HasValue ? "missing" : "stale");
                if (!blocked)
                    result.Add(BoardOrigin.Library, s.Identifier.ToString(), s.Name, s.SensorType == SensorType.Voltage,
                        s.Min.HasValue && s.Value.HasValue ? s.Value.Value : double.NaN);
            }
            foreach (var child in hardware.SubHardware) blocked |= ReadChip(child, result);
            return blocked;
        }

        BoardReadings ReadBoards(out bool blocked)
        {
            var result = new BoardReadings();
            blocked = false;
            foreach (var board in computer.Hardware)
                if (board.HardwareType == HardwareType.Motherboard) blocked |= ReadChip(board, result);
            return result;
        }

        static void Shared(string provider, BoardReadings result)
        {
            try
            {
                using (var query = new ManagementObjectSearcher(@"root\" + provider,
                    "SELECT Identifier, Name, SensorType, Value FROM Sensor WHERE SensorType='Voltage' OR SensorType='Fan'"))
                {
                    query.Options.Timeout = TimeSpan.FromSeconds(1);
                    using (var rows = query.Get())
                    foreach (ManagementObject row in rows) using (row)
                    try
                    {
                        string path = Convert.ToString(row["Identifier"]);
                        if (row["Value"] == null || row["Value"] == DBNull.Value)
                        {
                            Diagnostics.Note("Shared: null value");
                            continue;
                        }
                        if (!(path.StartsWith("/lpc/", StringComparison.OrdinalIgnoreCase) ||
                            path.StartsWith("/motherboard/", StringComparison.OrdinalIgnoreCase) ||
                            path.StartsWith("/ec/", StringComparison.OrdinalIgnoreCase))) continue;
                        result.Add(BoardOrigin.Shared, provider + path, Convert.ToString(row["Name"]),
                            Convert.ToString(row["SensorType"]) == "Voltage", Convert.ToDouble(row["Value"]));
                    }
                    catch (Exception e) { Diagnostics.Fault("shared-row", e); Trace.WriteLine(e.Message); }
                }
            }
            catch (Exception e) { Diagnostics.Fault("shared-wmi", e); Trace.WriteLine(e.Message); }
        }

        [DllImport("ole32.dll", ExactSpelling = true)]
        static extern int CoCreateInstance(ref Guid clsid, IntPtr outer, uint context, ref Guid iid,
            [MarshalAs(UnmanagedType.Interface)] out object instance);

        static object Get(object obj, string key)
        {
            return obj.GetType().InvokeMember(key, BindingFlags.GetProperty, null, obj, null);
        }

        static void Release(object obj)
        {
            if (obj != null && Marshal.IsComObject(obj)) Marshal.ReleaseComObject(obj);
        }

        void Vendor(BoardReadings result)
        {
            if (DateTime.UtcNow < vendorRetry) { Diagnostics.Note("Vendor: retry deferred"); return; }
            try
            {
                Diagnostics.Note("Vendor: checking interface");
                if (asus == null)
                {
                    vendorRetry = DateTime.UtcNow.AddMinutes(1);
                    var provider = Type.GetTypeFromProgID("aaHM.acpiHmData2.1", false);
                    if (provider == null) { Diagnostics.Note("Vendor: interface absent"); return; }
                    // Only allow the installed out-of-process monitoring server, never an in-proc extension.
                    Guid clsid = provider.GUID, dispatch = new Guid("00020400-0000-0000-C000-000000000046");
                    Marshal.ThrowExceptionForHR(CoCreateInstance(ref clsid, IntPtr.Zero, 4, ref dispatch, out asus));
                    vendorRetry = DateTime.MinValue;
                }
                asus.GetType().InvokeMember("Refresh", BindingFlags.InvokeMethod, null, asus, null);
                object sensors = Get(asus, "Sensors");
                try
                {
                    foreach (object sensor in (System.Collections.IEnumerable)sensors)
                    {
                        try
                        {
                            var raw = Get(sensor, "current");
                            if (raw == null || raw == DBNull.Value) { Diagnostics.Note("Vendor: missing value"); continue; }
                            string name = Convert.ToString(Get(sensor, "name"));
                            result.Add(BoardOrigin.Vendor, "aaHM/" + Get(sensor, "id"), name,
                                name.EndsWith(" (mV)", StringComparison.OrdinalIgnoreCase), Convert.ToDouble(raw));
                        }
                        catch (Exception e) { Diagnostics.Fault("vendor-row", e); Trace.WriteLine(e.Message); }
                        finally { Release(sensor); }
                    }
                }
                finally { Release(sensors); }
            }
            catch (Exception e)
            {
                Diagnostics.Fault("vendor", e);
                Trace.WriteLine(e.Message);
                Dispose();
                vendorRetry = DateTime.UtcNow.AddSeconds(30);
            }
        }

        public BoardReadings Read(bool desktop)
        {
            var result = new BoardReadings();
            try
            {
                ScanMonitors(clock.ElapsedMilliseconds, 10000);
                if (Diagnostics.Active)
                {
                    Diagnostics.Note(!desktop ? "Board + vendor skipped: desktop policy not met" :
                        clock.ElapsedMilliseconds < retryChip ? "Board: error backoff" :
                        avoidChip ? "Board: another monitor detected; direct access skipped" : "Board: direct enabled");
                    Diagnostics.Note(libre || open ? "Shared: querying WMI" : "Shared: no compatible provider detected");
                }
                if (clock.ElapsedMilliseconds >= retryChip)
                    computer.IsMotherboardEnabled = desktop && !avoidChip;
                if (clock.ElapsedMilliseconds >= retryChip && computer.IsMotherboardEnabled)
                {
                    bool blocked;
                    result = ReadBoards(out blocked);
                    long start = clock.ElapsedMilliseconds;
                    if (recovery.Begin(start, blocked, result.RejectedCore, result.HasDirectCore))
                    {
                        // Re-enumerate only the board group. Never merge old and new chip samples.
                        Diagnostics.Fault("board-reopen");
                        ScanMonitors(start, 2000);
                        computer.IsMotherboardEnabled = false;
                        if (!avoidChip)
                        {
                            computer.IsMotherboardEnabled = true;
                            result = ReadBoards(out blocked);
                            if (result.HasDirectCore) recovery.Recovered(start, clock.ElapsedMilliseconds);
                        }
                    }
                    failureDelay = 10000;
                }
            }
            catch (Exception e)
            {
                Trace.WriteLine(e.Message);
                Diagnostics.Fault("board-chip", e);
                retryChip = clock.ElapsedMilliseconds + failureDelay;
                failureDelay = Math.Min(300000, failureDelay * 2);
                try { computer.IsMotherboardEnabled = false; }
                catch (Exception closeError) { Trace.WriteLine(closeError.Message); }
            }
            if (libre) Shared("LibreHardwareMonitor", result);
            if (open) Shared("OpenHardwareMonitor", result);
            if (desktop) Vendor(result);
            else if (asus != null) Dispose();
            return result;
        }

        public void Dispose()
        {
            Release(asus);
            asus = null;
        }
    }
}
