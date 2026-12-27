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
        DateTime vendorRetry, scan, nextReopen;
        int failedCore;
        bool libre, open, avoidChip;

        public BoardProvider(Computer computer) { this.computer = computer; }

        static bool Running(string name)
        {
            var matches = Process.GetProcessesByName(name);
            foreach (var process in matches) process.Dispose();
            return matches.Length != 0;
        }

        static void ReadChip(IHardware hardware, BoardReadings result)
        {
            foreach (var s in hardware.Sensors)
                if (s.SensorType == SensorType.Voltage || s.SensorType == SensorType.Fan) s.ResetMin();
            hardware.Update();
            foreach (var s in hardware.Sensors)
                if (s.SensorType == SensorType.Fan || s.SensorType == SensorType.Voltage)
                    result.Add(BoardOrigin.Library, s.Identifier.ToString(), s.Name, s.SensorType == SensorType.Voltage,
                        s.Min.HasValue && s.Value.HasValue ? s.Value.Value : double.NaN);
            foreach (var child in hardware.SubHardware) ReadChip(child, result);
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
                    {
                        string path = Convert.ToString(row["Identifier"]);
                        if (row["Value"] == null || !(path.StartsWith("/lpc/", StringComparison.OrdinalIgnoreCase) ||
                            path.StartsWith("/motherboard/", StringComparison.OrdinalIgnoreCase) ||
                            path.StartsWith("/ec/", StringComparison.OrdinalIgnoreCase))) continue;
                        result.Add(BoardOrigin.Shared, provider + path, Convert.ToString(row["Name"]),
                            Convert.ToString(row["SensorType"]) == "Voltage", Convert.ToDouble(row["Value"]));
                    }
                }
            }
            catch (Exception e) { Trace.WriteLine(e.Message); }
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
            if (DateTime.UtcNow < vendorRetry) return;
            try
            {
                if (asus == null)
                {
                    vendorRetry = DateTime.UtcNow.AddMinutes(1);
                    var provider = Type.GetTypeFromProgID("aaHM.acpiHmData2.1", false);
                    if (provider == null) return;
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
                            if (raw == null || raw == DBNull.Value) continue;
                            string name = Convert.ToString(Get(sensor, "name"));
                            result.Add(BoardOrigin.Vendor, "aaHM/" + Get(sensor, "id"), name,
                                name.EndsWith(" (mV)", StringComparison.OrdinalIgnoreCase), Convert.ToDouble(raw));
                        }
                        catch (Exception e) { Trace.WriteLine(e.Message); }
                        finally { Release(sensor); }
                    }
                }
                finally { Release(sensors); }
            }
            catch (Exception e)
            {
                Trace.WriteLine(e.Message);
                Dispose();
                vendorRetry = DateTime.UtcNow.AddSeconds(30);
            }
        }

        public BoardReadings Read(bool desktop)
        {
            var result = new BoardReadings();
            if (DateTime.UtcNow >= scan)
            {
                libre = Running("LibreHardwareMonitor");
                open = Running("OpenHardwareMonitor");
                avoidChip = libre || open || Running("HWiNFO64") || Running("HWiNFO32") ||
                    Running("HWMonitor") || Running("AIDA64");
                scan = DateTime.UtcNow.AddSeconds(10);
            }
            try
            {
                computer.IsMotherboardEnabled = desktop && !avoidChip;
                if (computer.IsMotherboardEnabled)
                    foreach (var board in computer.Hardware)
                        if (board.HardwareType == HardwareType.Motherboard) ReadChip(board, result);
                failedCore = result.RejectedCore && !result.HasDirectCore ? failedCore + 1 : 0;
                // Recover through the public API only. Never force a register unlock or spin on bad data.
                if (failedCore >= 2 && DateTime.UtcNow >= nextReopen)
                {
                    nextReopen = DateTime.UtcNow.AddMinutes(1);
                    computer.IsMotherboardEnabled = false;
                    failedCore = 0;
                }
            }
            catch (Exception e) { Trace.WriteLine(e.Message); avoidChip = true; }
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
