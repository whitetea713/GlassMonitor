using System;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace GlassMonitor
{
    internal sealed class GpuDetails
    {
        public readonly Reading Clock, Temperature, Power, Fan;
        public int ClockCode, TemperatureCode, PowerCode;
        public NvmlFans Fans;

        public void AppendFanDiagnostics(StringBuilder report)
        {
            Fans.AppendTo(report);
        }

        public GpuDetails(DateTime utc, double ghz, double celsius, double watts, double rpm)
        {
            Clock = new Reading(ghz, Unit.GHz, Source.Nvml, utc);
            Temperature = new Reading(celsius, Unit.Celsius, Source.Nvml, utc);
            Power = new Reading(watts, Unit.Watts, Source.Nvml, utc);
            Fan = new Reading(rpm, Unit.Rpm, Source.Nvml, utc);
        }
    }

    // Part of the published snapshot. The first failure ends the loop, so only
    // the last attempted fan can have a nonzero code. Keep common cards inline.
    internal struct NvmlFans
    {
        public enum MissingApi { None, Count, Rpm }
        public MissingApi Cached;
        public uint Count;
        int countCode, rpmCode;
        uint attempted, first, second, third;
        uint[] extra;
        const uint Limit = 32, InvalidRpm = 30000;

        public bool Begin(int result, uint count)
        {
            countCode = result;
            Count = count;
            return result == 0 && count > 0 && count <= Limit;
        }

        public bool Record(int result, uint rpm)
        {
            rpmCode = result;
            uint index = attempted++;
            if (result != 0) return false;
            if (index == 0) first = rpm;
            else if (index == 1) second = rpm;
            else if (index == 2) third = rpm;
            else
            {
                if (extra == null) extra = new uint[Count - 3];
                extra[index - 3] = rpm;
            }
            return rpm < InvalidRpm;
        }

        public void AppendTo(StringBuilder report)
        {
            var culture = CultureInfo.InvariantCulture;
            report.Append("NVML fan count code=");
            if (Cached != MissingApi.None)
            {
                report.AppendLine(Cached == MissingApi.Count ?
                    "not-queried value=N/A result=cached-count-api-missing" :
                    "not-queried value=N/A result=cached-rpm-api-missing");
                return;
            }
            string status = countCode == -1 ? "count-api-missing" : countCode != 0 ? "count-query-failed" :
                Count == 0 ? "no-fans-reported" : Count > Limit ? "count-out-of-range" : "ok";
            report.Append(countCode.ToString(culture)).Append(" value=")
                .Append(countCode == 0 ? Count.ToString(culture) : "N/A").Append(" result=").AppendLine(status);
            if (countCode != 0 || Count > Limit) return;
            for (uint i = 0; i < Count; i++)
            {
                report.Append("NVML fan[").Append(i.ToString(culture)).Append("] code=");
                if (i >= attempted)
                    report.AppendLine("not-queried driverExpectedRpm=N/A result=short-circuit");
                else if (i + 1 == attempted && rpmCode != 0)
                    report.Append(rpmCode.ToString(culture)).Append(" driverExpectedRpm=N/A result=")
                        .AppendLine(rpmCode == -1 ? "rpm-api-missing" : "rpm-query-failed");
                else
                {
                    uint rpm = i == 0 ? first : i == 1 ? second : i == 2 ? third : extra[i - 3];
                    report.Append("0 driverExpectedRpm=").Append(rpm.ToString(culture)).Append(" result=")
                        .AppendLine(rpm >= InvalidRpm ? "rpm-out-of-range" : "ok");
                }
            }
        }
    }

    // Accessed only by the serialized GPU worker. The driver supplies nvml.dll in System32.
    internal sealed class Nvml : IDisposable
    {
        const string Library = "nvml.dll";
        [DllImport(Library)] static extern int nvmlInit_v2();
        [DllImport(Library)] static extern int nvmlShutdown();
        [DllImport(Library, ExactSpelling = true, CharSet = CharSet.Ansi)]
        static extern int nvmlDeviceGetHandleByPciBusId_v2(string pci, out IntPtr handle);
        [DllImport(Library)] static extern int nvmlDeviceGetClockInfo(IntPtr handle, uint kind, out uint value);
        [DllImport(Library)] static extern int nvmlDeviceGetTemperature(IntPtr handle, uint kind, out uint value);
        [DllImport(Library)] static extern int nvmlDeviceGetPowerUsage(IntPtr handle, out uint value);
        [DllImport(Library)] static extern int nvmlDeviceGetNumFans(IntPtr handle, out uint count);
        [DllImport(Library)] static extern int nvmlDeviceGetFanSpeedRPM(IntPtr handle, ref FanSpeed speed);

        [StructLayout(LayoutKind.Sequential)]
        struct FanSpeed { public uint Version, Index, Speed; }

        bool initialized;
        NvmlFans.MissingApi fanApiMissing;
        IntPtr handle;
        string identity, retryReason;
        DateTime retryAfter;

        public void Dispose()
        {
            handle = IntPtr.Zero;
            identity = null;
            if (!initialized) return;
            initialized = false;
            try { nvmlShutdown(); }
            catch (EntryPointNotFoundException) { }
        }

        void BackOff(string reason)
        {
            Dispose();
            retryReason = "driver-backoff/" + reason;
            retryAfter = DateTime.UtcNow.AddSeconds(30);
        }

        double ReadFans(out NvmlFans fans, Func<bool> guard)
        {
            fans = new NvmlFans { Cached = fanApiMissing };
            if (fanApiMissing != NvmlFans.MissingApi.None) return double.NaN;
            try
            {
                uint n;
                int code = nvmlDeviceGetNumFans(handle, out n);
                if (!fans.Begin(code, n)) return double.NaN;
                double sum = 0;
                for (uint i = 0; i < n; i++)
                {
                    var fan = new FanSpeed { Version = (1u << 24) | (uint)Marshal.SizeOf(typeof(FanSpeed)), Index = i };
                    if (guard != null && !guard()) return double.NaN;
                    code = nvmlDeviceGetFanSpeedRPM(handle, ref fan);
                    if (!fans.Record(code, fan.Speed)) return double.NaN;
                    sum += fan.Speed;
                }
                return sum / n;
            }
            catch (EntryPointNotFoundException)
            {
                fanApiMissing = fans.Count == 0 ? NvmlFans.MissingApi.Count : NvmlFans.MissingApi.Rpm;
                if (fanApiMissing == NvmlFans.MissingApi.Count) fans.Begin(-1, 0);
                else fans.Record(-1, 0);
                return double.NaN;
            }
        }

        // Laptop access is scoped to a single batch. Never keep driver handles
        // between polls, including when the UI stalls or the selection changes.
        public GpuDetails Read(Adapter card, int state, int nvidiaCount, out string skipReason,
                               Func<bool> mobileGuard = null)
        {
            if (DateTime.UtcNow < retryAfter) { skipReason = retryReason; return null; }
            skipReason = null;
            try
            {
                Func<bool> guard = null;
                if (mobileGuard != null)
                    guard = delegate {
                        if (card == null || !card.Known || card.Integrated || card.Vendor != 1 ||
                            nvidiaCount != 1 || state != 1 || card.Node == 0) return false;
                        var profile = GpuAccess.Current();
                        return profile.MobileAc && mobileGuard() && card.Power() == 1;
                    };
                if (!(guard == null ? GpuAccess.CanPoll(card, state, nvidiaCount) : guard()))
                {
                    skipReason = card == null ? "adapter-unresolved" : card.Vendor != 1 ? "other-vendor" :
                        state != 1 ? "not-active" : !card.Known ? "adapter-unresolved" : card.Integrated ? "integrated" :
                        nvidiaCount != 1 ? "nvidia-count" : "access-guard";
                    Dispose();
                    return null;
                }
                string pci = card.PciBusId();
                if (pci == null) { skipReason = "adapter-unresolved"; Dispose(); return null; }
                string key = card.Id + "/" + card.Counter + "/" + pci;
                if (identity != key)
                {
                    Dispose();
                    if (guard == null ? card.Power() != 1 : !guard()) { skipReason = "not-active"; return null; }
                    initialized = nvmlInit_v2() == 0;
                    if (!initialized) skipReason = "init-failed";
                    else if (guard == null ? !GpuAccess.CanPoll(card, state, nvidiaCount) : !guard())
                    {
                        skipReason = "access-guard";
                        Dispose();
                        return null;
                    }
                    else if (nvmlDeviceGetHandleByPciBusId_v2(pci, out handle) != 0 || handle == IntPtr.Zero)
                        skipReason = "handle-unavailable";
                    if (skipReason != null)
                    {
                        BackOff(skipReason);
                        return null;
                    }
                    identity = key;
                }

                if (guard == null ? card.Power() != 1 : !guard()) { skipReason = "not-active"; Dispose(); return null; }
                uint clock, heat, power;
                int c = nvmlDeviceGetClockInfo(handle, 0, out clock);
                if (guard != null && !guard()) { skipReason = "mobile guard changed"; return null; }
                int t = nvmlDeviceGetTemperature(handle, 0, out heat);
                if (guard != null && !guard()) { skipReason = "mobile guard changed"; return null; }
                int p = nvmlDeviceGetPowerUsage(handle, out power);
                if (guard != null && !guard()) { skipReason = "mobile guard changed"; return null; }
                NvmlFans fans;
                var values = new GpuDetails(DateTime.UtcNow,
                    c == 0 && clock > 0 && clock < 10000 ? clock / 1000.0 : double.NaN,
                    t == 0 && heat < 150 ? heat : double.NaN,
                    p == 0 && power < 3000000 ? power / 1000.0 : double.NaN,
                    ReadFans(out fans, guard)) {
                        ClockCode = c, TemperatureCode = t, PowerCode = p, Fans = fans
                    };
                if (guard != null && !guard()) { skipReason = "mobile guard changed"; return null; }
                if (!values.Clock.Valid && !values.Temperature.Valid && !values.Power.Valid && !values.Fan.Valid)
                    BackOff("no-valid-readings");
                return values;
            }
            catch (DllNotFoundException) { skipReason = "dll-unavailable"; }
            catch (EntryPointNotFoundException) { skipReason = "api-missing"; }
            catch (BadImageFormatException) { skipReason = "bad-image"; }
            finally { if (mobileGuard != null) Dispose(); }
            BackOff(skipReason);
            return null;
        }
    }
}
