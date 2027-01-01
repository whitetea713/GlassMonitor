using System;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace GlassMonitor
{
    // Fixed read-only ASUS EC tachometer status queries. No initialization,
    // event registration, mode changes, direct EC ports or display-driver calls.
    // Protocol references: ASUS WMI DSTS in Linux platform/x86/asus-wmi.c
    // (fan*_input_show) and the ATKACPI transport in seerge/g-helper.
    internal sealed class AsusFanStatus
    {
        // The third tachometer does not imply a physical position or a role.
        static readonly uint[] Id = { 0x00110013, 0x00110014, 0x00110031 };
        static readonly string[] Label = { "CPU Fan", "GPU Fan", "Fan 3" };
        const uint Present = 0x10000;

        [DllImport("kernel32.dll", EntryPoint = "CreateFileW", ExactSpelling = true,
            CharSet = CharSet.Unicode, SetLastError = true)]
        static extern SafeFileHandle Open(string name, uint access, FileShare share, IntPtr security,
            FileMode creation, uint flags, IntPtr template);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool DeviceIoControl(SafeFileHandle device, uint code, [In] uint[] request,
            uint size, [Out] uint[] reply, uint capacity, out uint returned, IntPtr overlapped);

        readonly uint[] request = { 0x53545344, 8, 0, 0 }; // DSTS, argument size, fan ID, reserved
        readonly uint[] reply = new uint[4];
        readonly ProbeRetry open = new ProbeRetry();
        readonly ProbeRetry[] retry = { new ProbeRetry(), new ProbeRetry(), new ProbeRetry() };
        readonly int[] errors = new int[3];
        readonly uint[] words = new uint[3];
        int sampled;
        string status = "initializing";

        internal static int Decode(uint word)
        {
            // DSTS bits 16..18 are presence, user and BIOS flags. These
            // specific three status endpoints report hundreds of RPM.
            if ((word & Present) == 0 || (word & 0xfff80000u) != 0) return -1;
            int units = (int)(word & 65535);
            return units <= 120 ? units * 100 : -1;
        }

        internal int Due(int mask, long now)
        {
            if (!open.Due(now)) return 0;
            for (int i = 0; i < Id.Length; i++)
                if (!retry[i].Due(now)) mask &= ~(1 << i);
            return mask & 7;
        }

        internal void Resume()
        {
            open.Resume();
            foreach (var channel in retry) channel.Resume();
        }

        internal void Record(int index, uint raw, int error, long now)
        {
            words[index] = raw;
            errors[index] = error;
            sampled |= 1 << index;
            var channel = retry[index];
            int rpm = error == 0 ? Decode(raw) : -1;
            // ERROR_NOT_SUPPORTED or ASUS_WMI_UNSUPPORTED_METHOD. A missing
            // presence bit alone is not conclusive during service startup.
            if (error == 50 || (error == 0 && raw == 0xfffffffe)) channel.Unsupported();
            else if (rpm < 0) channel.Fail(now);
            else if (rpm == 0 && !channel.Worked) channel.WaitForSpin(now);
            else channel.Success();
        }

        internal void Defer(long now, int error = 0)
        {
            sampled = 0;
            if (error == 50) open.Unsupported();
            else open.Fail(now);
            status = (error == 0 ? "query failed" : "open error=" + error) + "; " + open.State;
        }

        internal void Poll(int mask, long now)
        {
            sampled = 0;
            // Use the global device name, no user-supplied path or command.
            // GENERIC_READ; SECURITY_SQOS_PRESENT with anonymous impersonation.
            using (var device = Open(@"\\.\Global\ATKACPI", 0x80000000, FileShare.ReadWrite,
                IntPtr.Zero, FileMode.Open, 0x00100000, IntPtr.Zero))
            {
                if (device.IsInvalid)
                {
                    Defer(now, Marshal.GetLastWin32Error());
                    return;
                }
                status = "DSTS";
                for (int i = 0; i < Id.Length; i++)
                {
                    if ((mask & (1 << i)) == 0) continue;
                    request[2] = Id[i];
                    reply[0] = 0;
                    uint bytes;
                    bool ok = DeviceIoControl(device, 0x0022240C, request, 16, reply, 16, out bytes, IntPtr.Zero);
                    int error = !ok ? Marshal.GetLastWin32Error() : bytes < 4 || bytes > 16 ? -1 : 0;
                    Record(i, reply[0], error, now);
                }
                open.Success();
            }
        }

        internal void Publish(BoardReadings board, int allowed)
        {
            // A report uses only the completed batch. Recheck competing
            // sources here because they may have returned since scheduling.
            for (int i = 0; i < Id.Length; i++)
            {
                if ((sampled & (1 << i)) == 0) continue;
                int rpm = errors[i] == 0 ? Decode(words[i]) : -1;
                bool needed = (allowed & (1 << i)) != 0;
                bool confirmed = retry[i].Worked;
                if (Diagnostics.Active)
                    Diagnostics.Summary("Board.Vendor.ATKACPI." + (i + 1) + " " + Label[i] +
                        (errors[i] != 0 ? " query error=" + errors[i] : " DSTS=0x" + words[i].ToString("X8") +
                        (rpm < 0 ? " invalid" : !needed ? " preferred source available" :
                        !confirmed ? " initial zero unconfirmed" : " rpm=" + rpm)));
                if (needed && rpm >= 0 && confirmed)
                    board.Add(BoardOrigin.Vendor, "ATKACPI/" + Id[i], Label[i], false, rpm, BoardProbe.AsusDsts, i + 1);
            }
            sampled = 0;
        }

        internal void Describe(int mask, long now)
        {
            if (!Diagnostics.Active) return;
            Diagnostics.Summary("Board.Vendor.ATKACPI: " + (mask == 0 ? "other fan bank present" : status));
            for (int i = 0; i < Id.Length; i++)
                if ((mask & (1 << i)) != 0 && !retry[i].Due(now) && status == "DSTS")
                    Diagnostics.Summary("ATKACPI." + (i + 1) + " " + retry[i].State + ", last " +
                        (errors[i] != 0 ? "error=" + errors[i] : "DSTS=0x" + words[i].ToString("X8")));
        }
    }
}
