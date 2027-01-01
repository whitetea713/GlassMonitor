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
        bool libre, open, avoidChip, vendorAbsent;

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

        static void ReportFailure(string stage, Exception error)
        {
            if (!Diagnostics.Active) return;
            if (error is TargetInvocationException && error.InnerException != null) error = error.InnerException;
            var wmi = error as ManagementException;
            int code = wmi == null ? error.HResult : (int)wmi.ErrorCode;
            bool timeout = error is TimeoutException || code == (int)ManagementStatus.Timedout ||
                code == unchecked((int)0x800705B4) || code == unchecked((int)0x80043001);
            Diagnostics.Summary(stage + (timeout ? ": timeout" : ": query failed") + " code=0x" + code.ToString("X8"));
        }

        static bool ReadChip(IHardware hardware, BoardReadings result)
        {
            var probe = BoardProbe.Unknown;
            int fans = 0, missing = 0;
            if (Diagnostics.Active)
            {
                switch (hardware.HardwareType)
                {
                    case HardwareType.Motherboard: probe = BoardProbe.Motherboard; break;
                    case HardwareType.SuperIO: probe = BoardProbe.SuperIO; break;
                    case HardwareType.EmbeddedController: probe = BoardProbe.EmbeddedController; break;
                    default: probe = BoardProbe.Other; break;
                }
                Diagnostics.Note(BoardReadings.ProbeName(probe) + ": updating");
            }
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
                if (Diagnostics.Active)
                {
                    if (s.SensorType == SensorType.Fan)
                    {
                        fans++;
                        if (!s.Min.HasValue || !s.Value.HasValue) missing++;
                    }
                    if (blocked || (!s.Min.HasValue && s.Value.HasValue))
                        Diagnostics.Raw(BoardReadings.ProbeName(probe) + "." + s.Index, s.Name, s.Value ?? float.NaN,
                            s.SensorType == SensorType.Fan ? "rpm" : "V", blocked ? "chip saturated; discarded" : "stale");
                }
                if (!blocked)
                    result.Add(BoardOrigin.Library, s.Identifier.ToString(), s.Name, s.SensorType == SensorType.Voltage,
                        s.Min.HasValue && s.Value.HasValue ? s.Value.Value : double.NaN, probe, Diagnostics.Active ? s.Index : -1);
            }
            if (Diagnostics.Active)
            {
                BoardReadings.FanSummary(probe, fans, blocked ? fans : 0, 0, missing);
                if (blocked) Diagnostics.Summary(BoardReadings.ProbeName(probe) + ": saturated chip sample discarded");
            }
            foreach (var child in hardware.SubHardware) blocked |= ReadChip(child, result);
            return blocked;
        }

        BoardReadings ReadBoards(out bool blocked)
        {
            var result = new BoardReadings();
            blocked = false;
            bool found = false;
            foreach (var board in computer.Hardware)
                if (board.HardwareType == HardwareType.Motherboard)
                {
                    found = true;
                    blocked |= ReadChip(board, result);
                }
            if (!found) Diagnostics.Summary("Board.LHM: no motherboard enumerated");
            return result;
        }

        static void Shared(string provider, BoardReadings result)
        {
            var probe = provider == "LibreHardwareMonitor" ? BoardProbe.SharedLhm : BoardProbe.SharedOhm;
            int rowsSeen = 0, fans = 0, filtered = 0, missing = 0, errors = 0;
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
                        object raw = row["Value"];
                        bool missingValue = raw == null || raw == DBNull.Value;
                        bool allowed = path.StartsWith("/lpc/", StringComparison.OrdinalIgnoreCase) ||
                            path.StartsWith("/motherboard/", StringComparison.OrdinalIgnoreCase) ||
                            path.StartsWith("/ec/", StringComparison.OrdinalIgnoreCase);
                        if (Diagnostics.Active)
                        {
                            // The query already returned these fields. Never print the identifier.
                            rowsSeen++;
                            if (Convert.ToString(row["SensorType"]) == "Fan")
                            {
                                fans++;
                                if (missingValue) missing++;
                                if (!allowed) filtered++;
                                if (missingValue || !allowed)
                                    Diagnostics.Raw(BoardReadings.ProbeName(probe) + "." + rowsSeen,
                                        Convert.ToString(row["Name"]), missingValue ? double.NaN : Convert.ToDouble(raw),
                                        "rpm", !allowed ? "filtered: not a board path" : "missing value");
                            }
                        }
                        if (missingValue || !allowed) continue;
                        result.Add(BoardOrigin.Shared, provider + path, Convert.ToString(row["Name"]),
                            Convert.ToString(row["SensorType"]) == "Voltage", Convert.ToDouble(raw), probe, rowsSeen);
                    }
                    catch (Exception e) { errors++; Diagnostics.Fault("shared-row", e); Trace.WriteLine(e.Message); }
                }
            }
            catch (Exception e)
            {
                errors++;
                ReportFailure(BoardReadings.ProbeName(probe), e);
                Diagnostics.Fault("shared-wmi", e);
                Trace.WriteLine(e.Message);
            }
            BoardReadings.FanSummary(probe, fans, filtered, errors, missing);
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
            if (DateTime.UtcNow < vendorRetry)
            {
                Diagnostics.Summary(vendorAbsent ? "Board.Vendor.aaHM: interface absent on last check; retry deferred" :
                    "Board.Vendor.aaHM: error backoff");
                return;
            }
            int rowsSeen = 0, fans = 0, missing = 0, errors = 0;
            try
            {
                if (asus == null)
                {
                    vendorRetry = DateTime.UtcNow.AddMinutes(1);
                    var provider = Type.GetTypeFromProgID("aaHM.acpiHmData2.1", false);
                    vendorAbsent = provider == null;
                    if (vendorAbsent) { Diagnostics.Summary("Board.Vendor.aaHM: interface absent"); return; }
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
                            if (Diagnostics.Active) rowsSeen++;
                            var raw = Get(sensor, "current");
                            if (raw == null || raw == DBNull.Value) { missing++; continue; }
                            string name = Convert.ToString(Get(sensor, "name"));
                            if (Diagnostics.Active && BoardReadings.FanLike(name)) fans++;
                            result.Add(BoardOrigin.Vendor, "aaHM/" + Get(sensor, "id"), name,
                                name.EndsWith(" (mV)", StringComparison.OrdinalIgnoreCase), Convert.ToDouble(raw), BoardProbe.Asus, rowsSeen);
                        }
                        catch (Exception e) { errors++; Diagnostics.Fault("vendor-row", e); Trace.WriteLine(e.Message); }
                        finally { Release(sensor); }
                    }
                }
                finally { Release(sensors); }
            }
            catch (Exception e)
            {
                errors++;
                ReportFailure("Board.Vendor.aaHM", e);
                Diagnostics.Fault("vendor", e);
                Trace.WriteLine(e.Message);
                Dispose();
                vendorAbsent = false;
                vendorRetry = DateTime.UtcNow.AddSeconds(30);
            }
            BoardReadings.FanSummary(BoardProbe.Asus, fans, 0, errors, missing);
        }

        public BoardReadings Read(bool desktop)
        {
            var result = new BoardReadings();
            try
            {
                ScanMonitors(clock.ElapsedMilliseconds, 10000);
                if (Diagnostics.Active)
                {
                    Diagnostics.Summary(!desktop ? "Board.LHM + Board.Vendor.aaHM skipped: desktop policy not met" :
                        clock.ElapsedMilliseconds < retryChip ? "Board.LHM: error backoff" :
                        avoidChip ? "Board.LHM skipped: monitor conflict avoidance" : "Board.LHM: direct enabled");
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
                            Diagnostics.Summary("Board.LHM: retry after chip recovery; only second scan used if successful");
                            result = ReadBoards(out blocked);
                            if (result.HasDirectCore) recovery.Recovered(start, clock.ElapsedMilliseconds);
                        }
                        else Diagnostics.Summary("Board.LHM: retry skipped for monitor conflict avoidance");
                    }
                    failureDelay = 10000;
                }
            }
            catch (Exception e)
            {
                ReportFailure("Board.LHM", e);
                Trace.WriteLine(e.Message);
                Diagnostics.Fault("board-chip", e);
                retryChip = clock.ElapsedMilliseconds + failureDelay;
                failureDelay = Math.Min(300000, failureDelay * 2);
                try { computer.IsMotherboardEnabled = false; }
                catch (Exception closeError) { Trace.WriteLine(closeError.Message); }
            }
            if (libre) Shared("LibreHardwareMonitor", result);
            else Diagnostics.Summary("Board.Shared.LHM: provider not detected");
            if (open) Shared("OpenHardwareMonitor", result);
            else Diagnostics.Summary("Board.Shared.OHM: provider not detected");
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
