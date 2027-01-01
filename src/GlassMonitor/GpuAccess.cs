using System;
using System.Runtime.InteropServices;

namespace GlassMonitor
{
    // This policy is consulted before the first vendor call and on every subsequent poll.
    internal static class GpuAccess
    {
        [DllImport("powrprof.dll")]
        static extern int PowerDeterminePlatformRoleEx(int version);
        [DllImport("kernel32.dll")]
        static extern bool GetSystemPowerStatus([Out] byte[] status);

        internal static bool Allowed(Adapter card, int state, int nvidiaCount, int role,
                                     int ac, int battery, int saver)
        {
            return card != null && card.Vendor == 1 && card.Known && !card.Integrated &&
                   nvidiaCount == 1 && state == 1 && new Profile(role, ac, battery, saver).Desktop;
        }

        internal struct Profile
        {
            public readonly bool Desktop, Economy, Mobile, MobileAc;
            public Profile(int role, int ac, int battery, int saver)
            {
                Economy = ac != 1 || saver != 0;
                Desktop = !Economy && role == 1 && battery == 128;
                // PlatformRoleMobile. This must never grant the host desktop access.
                Mobile = role == 2;
                MobileAc = Mobile && !Economy && (battery & ~15) == 0;
            }
        }

        internal static Profile Current()
        {
            var status = new byte[12];
            if (!GetSystemPowerStatus(status)) return new Profile(0, 255, 255, 1);
            return new Profile(PowerDeterminePlatformRoleEx(2), status[0], status[1], status[3]);
        }

        internal static bool CanPoll(Adapter card, int state, int nvidiaCount)
        {
            if (card == null || card.Vendor != 1 || state != 1) return false;
            var status = new byte[12];
            return GetSystemPowerStatus(status) &&
                   Allowed(card, state, nvidiaCount, PowerDeterminePlatformRoleEx(2), status[0], status[1], status[3]) &&
                   card.Power() == 1;
        }
    }
}
