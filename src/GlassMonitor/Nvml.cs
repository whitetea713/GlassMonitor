using System;
using System.Runtime.InteropServices;

namespace GlassMonitor
{
    internal sealed class GpuDetails
    {
        public readonly Reading Clock, Temperature, Power, Fan;
        public int ClockCode, TemperatureCode, PowerCode, FanCode;
        public uint FanCount;

        public GpuDetails(DateTime utc, double ghz, double celsius, double watts, double rpm)
        {
            Clock = new Reading(ghz, Unit.GHz, Source.Nvml, utc);
            Temperature = new Reading(celsius, Unit.Celsius, Source.Nvml, utc);
            Power = new Reading(watts, Unit.Watts, Source.Nvml, utc);
            Fan = new Reading(rpm, Unit.Rpm, Source.Nvml, utc);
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

        bool initialized, fanApiMissing;
        IntPtr handle;
        string identity;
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

        void BackOff()
        {
            Dispose();
            retryAfter = DateTime.UtcNow.AddSeconds(30);
        }

        double ReadFans(out int code, out uint count)
        {
            code = -1;
            count = 0;
            if (fanApiMissing) return double.NaN;
            try
            {
                code = nvmlDeviceGetNumFans(handle, out count);
                uint n = count;
                if (code != 0 || n == 0 || n > 32) return double.NaN;
                double sum = 0;
                for (uint i = 0; i < n; i++)
                {
                    var fan = new FanSpeed { Version = (1u << 24) | (uint)Marshal.SizeOf(typeof(FanSpeed)), Index = i };
                    code = nvmlDeviceGetFanSpeedRPM(handle, ref fan);
                    if (code != 0 || fan.Speed >= 30000) return double.NaN;
                    sum += fan.Speed;
                }
                return sum / n;
            }
            catch (EntryPointNotFoundException) { code = -1; fanApiMissing = true; return double.NaN; }
        }

        public GpuDetails Read(Adapter card, int state, int nvidiaCount)
        {
            if (DateTime.UtcNow < retryAfter) return null;
            try
            {
                if (!GpuAccess.CanPoll(card, state, nvidiaCount))
                {
                    Dispose();
                    return null;
                }
                string pci = card.PciBusId();
                if (pci == null) { Dispose(); return null; }
                string key = card.Id + "/" + card.Counter + "/" + pci;
                if (identity != key)
                {
                    Dispose();
                    if (card.Power() != 1) return null;
                    initialized = nvmlInit_v2() == 0;
                    if (!initialized || !GpuAccess.CanPoll(card, state, nvidiaCount) || nvmlDeviceGetHandleByPciBusId_v2(pci, out handle) != 0 || handle == IntPtr.Zero)
                    {
                        BackOff();
                        return null;
                    }
                    identity = key;
                }

                if (card.Power() != 1) { Dispose(); return null; }
                uint clock, heat, power;
                int c = nvmlDeviceGetClockInfo(handle, 0, out clock);
                int t = nvmlDeviceGetTemperature(handle, 0, out heat);
                int p = nvmlDeviceGetPowerUsage(handle, out power);
                int fanCode;
                uint fans;
                var values = new GpuDetails(DateTime.UtcNow,
                    c == 0 && clock > 0 && clock < 10000 ? clock / 1000.0 : double.NaN,
                    t == 0 && heat < 150 ? heat : double.NaN,
                    p == 0 && power < 3000000 ? power / 1000.0 : double.NaN,
                    ReadFans(out fanCode, out fans)) {
                        ClockCode = c, TemperatureCode = t, PowerCode = p, FanCode = fanCode, FanCount = fans
                    };
                if (!values.Clock.Valid && !values.Temperature.Valid && !values.Power.Valid && !values.Fan.Valid)
                    BackOff();
                return values;
            }
            catch (DllNotFoundException) { BackOff(); }
            catch (EntryPointNotFoundException) { BackOff(); }
            catch (BadImageFormatException) { BackOff(); }
            return null;
        }
    }
}
