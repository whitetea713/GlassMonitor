using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Management;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using LibreHardwareMonitor.Hardware;

namespace GlassMonitor
{
    internal sealed class BoardProvider : IDisposable
    {
        readonly Computer computer;
        readonly ProbeRetry identity = new ProbeRetry(), vendorRetry = new ProbeRetry();
        long lastScan = -10000, lastRead = -1, retryChip;
        DateTime lastUtc;
        int failureDelay = 10000;
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly BoardRecovery recovery = new BoardRecovery();
        bool avoidChip, initialBios = true;
        FanRoute route;
        CoolingLayout layout;
        FirmwareFans firmware;
        readonly HashSet<string> present = new HashSet<string>();

        // Computer.SMBios is an opening-time snapshot. Only repeat the identity
        // lookup on a transient failure. Never re-open the whole Computer.
        void Identify(long now)
        {
            if (route != FanRoute.Pending || !identity.Due(now)) return;
            try
            {
                layout = GpuAccess.Current().Mobile ? CoolingLayout.Notebook : CoolingLayout.Desktop;
                bool reuse = initialBios;
                initialBios = false;
                var bios = reuse ? computer.SMBios : new SMBios();
                if (bios == null) { identity.Fail(now); return; }
                if (bios.SystemEnclosure != null)
                    layout = BoardReadings.Layout((int)bios.SystemEnclosure.Type, layout);
                string maker = bios.System == null ? null : bios.System.ManufacturerName;
                string board = bios.Board == null ? null : bios.Board.ManufacturerName;
                var selected = BoardReadings.Route(layout, maker, board);
                if (selected == FanRoute.Pending) { identity.Fail(now); return; }
                if (selected == FanRoute.Lenovo) firmware = new FirmwareFans();
                if (selected == FanRoute.AsusStatus) firmware = new FirmwareFans(true);
                route = selected;
            }
            catch (Exception e) { identity.Fail(now); Diagnostics.Fault("board-platform", e); }
        }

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

        bool ReadChip(IHardware hardware, BoardReadings result)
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
            var result = new BoardReadings(layout, present);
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

        // Desktop aaHM is an optional, out-of-process fan source. One outstanding
        // request at most. Never block CPU sampling on a slow service at login.
        struct VendorRow
        {
            public string Name, Path;
            public double Value;
            public bool Voltage;
        }
        readonly object gate = new object();
        readonly List<VendorRow> rows = new List<VendorRow>();
        object asus;
        bool busy, disposed, discard;
        long started;
        DateTime startedUtc;
        int missing, errors;
        string vendorState = "initializing";

        void Vendor(BoardReadings result, bool enabled, long now)
        {
            lock (gate)
            {
                if (busy)
                {
                    if (!enabled) discard = true;
                    Diagnostics.Summary(now - started > 1500 ? "Board.aaHM: timeout; request pending" : "Board.aaHM: pending");
                    return;
                }
                if (!enabled || discard)
                {
                    rows.Clear();
                    discard = false;
                    CloseVendor();
                    return;
                }
                if (Diagnostics.Active) Diagnostics.Summary("Board.Vendor.aaHM: " + vendorState +
                    (vendorRetry.Due(now) ? "" : " | " + vendorRetry.State));
                if (rows.Count != 0)
                {
                    if (FirmwareFans.Fresh(now - started, DateTime.UtcNow - startedUtc))
                    {
                        int fans = 0;
                        for (int i = 0; i < rows.Count; i++)
                        {
                            var row = rows[i];
                            if (!row.Voltage) fans++;
                            result.Add(BoardOrigin.Vendor, row.Path, row.Name, row.Voltage, row.Value, BoardProbe.Asus, i);
                        }
                        BoardReadings.FanSummary(BoardProbe.Asus, fans, 0, errors, missing);
                        if (result.HasVendorFan) vendorRetry.Success();
                        else if (result.WaitingForVendorFan) vendorRetry.WaitForSpin(now);
                        else vendorRetry.Fail(now);
                    }
                    else
                    {
                        Diagnostics.Summary("Board.aaHM: late sample discarded");
                        vendorRetry.Fail(now);
                    }
                    rows.Clear();
                }
                if (!vendorRetry.Due(now)) return;
                started = now;
                startedUtc = DateTime.UtcNow;
                busy = ThreadPool.QueueUserWorkItem(PollVendor);
            }
        }

        void PollVendor(object unused)
        {
            missing = errors = 0;
            try
            {
                if (asus == null)
                {
                    var provider = Type.GetTypeFromProgID("aaHM.acpiHmData2.1", false);
                    if (provider == null) { vendorState = "interface absent"; return; }
                    // Only allow the installed out-of-process monitoring server, never an in-proc extension.
                    Guid clsid = provider.GUID, dispatch = new Guid("00020400-0000-0000-C000-000000000046");
                    Marshal.ThrowExceptionForHR(CoCreateInstance(ref clsid, IntPtr.Zero, 4, ref dispatch, out asus));
                }
                asus.GetType().InvokeMember("Refresh", BindingFlags.InvokeMethod, null, asus, null);
                object sensors = Get(asus, "Sensors");
                try
                {
                    foreach (object sensor in (System.Collections.IEnumerable)sensors)
                    {
                        try
                        {
                            string name = Convert.ToString(Get(sensor, "name"));
                            bool voltage = name.EndsWith(" (mV)", StringComparison.OrdinalIgnoreCase) ||
                                name.EndsWith(" (V)", StringComparison.OrdinalIgnoreCase);
                            if (!voltage && !BoardReadings.FanLike(name)) continue;
                            var raw = Get(sensor, "current");
                            if (raw == null || raw == DBNull.Value) { missing++; continue; }
                            rows.Add(new VendorRow { Name = name, Path = "aaHM/" + Get(sensor, "id"),
                                Voltage = voltage, Value = Convert.ToDouble(raw) });
                        }
                        catch (Exception e) { errors++; Diagnostics.Fault("vendor-row", e); Trace.WriteLine(e.Message); }
                        finally { Release(sensor); }
                    }
                }
                finally { Release(sensors); }
                vendorState = rows.Count == 0 ? "empty" : "ready";
            }
            catch (Exception e)
            {
                Diagnostics.Fault("vendor", e);
                rows.Clear();
                if (e is TargetInvocationException && e.InnerException != null) e = e.InnerException;
                vendorState = "error=0x" + e.HResult.ToString("X8");
                if (e.HResult == unchecked((int)0x80004001) || e.HResult == unchecked((int)0x80070032))
                    vendorRetry.Unsupported();
            }
            finally
            {
                lock (gate)
                {
                    if (rows.Count == 0 && !discard) vendorRetry.Fail(clock.ElapsedMilliseconds);
                    if (disposed || discard || rows.Count == 0) CloseVendor();
                    busy = false;
                }
            }
        }

        public BoardReadings Read(bool desktop)
        {
            long now = clock.ElapsedMilliseconds;
            var utc = DateTime.UtcNow;
            if (lastRead >= 0 && (now - lastRead >= 30000 || (utc - lastUtc).TotalSeconds >= 30))
            {
                identity.Resume();
                lock (gate) if (!busy) vendorRetry.Resume();
                present.Clear();
            }
            lastRead = now;
            lastUtc = utc;
            Identify(now);
            var result = new BoardReadings(layout, present);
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
            if (route == FanRoute.AsusDesktop)
                Vendor(result, desktop && !avoidChip && result.NeedsDesktopFans, clock.ElapsedMilliseconds);
            if (Diagnostics.Active) Diagnostics.Summary("Board layout=" + layout +
                " | route=" + route + (route == FanRoute.Pending ? " | " + identity.State : ""));
            if (firmware != null)
            {
                if (avoidChip) Diagnostics.Summary("Board firmware skipped: monitor conflict avoidance");
                else firmware.Append(result);
            }
            return result;
        }

        public void Dispose()
        {
            if (firmware != null) firmware.Dispose();
            lock (gate)
            {
                disposed = true;
                if (!busy) CloseVendor();
            }
        }

        void CloseVendor()
        {
            try { Release(asus); }
            catch (Exception e) { Diagnostics.Fault("vendor-close", e); }
            asus = null;
        }
    }
}
