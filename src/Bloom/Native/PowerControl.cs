using System;
using System.Runtime.InteropServices;

namespace Bloom.Native;

/// What the PC can do of these, which does not change while it runs. `Sleep`: it can sleep, by stopping its processor (S3)
/// or with it on, as many laptops do. `ShutDown`: the user may shut it down; an administrator can take that away.
internal sealed record PowerAbilities(bool Sleep, bool ShutDown);

/// Restart, shut down, sign out, and the PC's own battery. Sleep and the displays are SystemControl's.
internal static class PowerControl
{
    public static unsafe PowerAbilities Abilities()
    {
        // SYSTEM_POWER_CAPABILITIES: 76 bytes, SystemS3 at 5, AoAc (modern standby) at 20
        byte* can = stackalloc byte[76];
        bool known = GetPwrCapabilities(can);
        return new PowerAbilities(known && (can[5] != 0 || can[20] != 0), AllowShutDown());
    }

    /// 0 to 100; null where the PC has no battery, or cannot say how full it is.
    public static int? Battery() => GetSystemPowerStatus(out var status) ? Level(status.Flag, status.Percent) : null;

    internal static int? Level(byte flag, byte percent)
    {
        const byte None = 128, Unknown = 255;
        // 255 as a flag has the bit of a missing battery too
        return (flag & None) == 0 && percent != Unknown ? Math.Min(percent, (byte)100) : null;
    }

    /// Asks the apps to close; one with unsaved work can hold it up, and Windows then asks the user. Returns at once. False:
    /// Windows refused, as while someone else is signed in, who would lose their work.
    public static bool Restart() => Leave(0x4 /* SHUTDOWN_RESTART */);

    /// As Restart; with fast startup where the user has it on, as the Start menu does.
    public static bool ShutDown() => Leave(0x8 | 0x200 /* SHUTDOWN_POWEROFF, SHUTDOWN_HYBRID */);

    /// As Restart, for this user alone.
    public static bool SignOut() => ExitWindowsEx(0 /* EWX_LOGOFF */, Planned);

    private const uint Planned = 0x80000000; // SHTDN_REASON_FLAG_PLANNED

    private static bool Leave(uint how)
    {
        if (!AllowShutDown()) return false;
        int answer = InitiateShutdown(null, null, 0, how, Planned);
        if (answer != 0) Core.Log.Write($"power: Windows refused ({answer})");
        return answer == 0;
    }

    /// Users have the privilege, but a process has to switch it on for itself.
    public static bool AllowShutDown()
    {
        const uint AdjustPrivileges = 0x20, Query = 0x8;
        if (!OpenProcessToken(GetCurrentProcess(), AdjustPrivileges | Query, out IntPtr token)) return false;
        try
        {
            var wanted = new Privilege { Count = 1, Attributes = 2 /* SE_PRIVILEGE_ENABLED */ };
            // it succeeds for a privilege the user does not have, and says so only in the last error
            return LookupPrivilegeValue(null, "SeShutdownPrivilege", out wanted.Luid)
                && AdjustTokenPrivileges(token, false, wanted, 0, IntPtr.Zero, IntPtr.Zero) && Marshal.GetLastPInvokeError() == 0;
        }
        finally
        {
            Win32.CloseHandle(token);
        }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct Privilege // TOKEN_PRIVILEGES with one of them
    {
        public uint Count;
        public long Luid;
        public uint Attributes;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PowerStatus // SYSTEM_POWER_STATUS
    {
        public byte OnMains, Flag, Percent, Saver;
        public int Seconds, FullSeconds;
    }

    [DllImport("powrprof.dll")] private static extern unsafe bool GetPwrCapabilities(byte* capabilities);
    [DllImport("kernel32.dll")] private static extern bool GetSystemPowerStatus(out PowerStatus status);
    [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentProcess();
    [DllImport("advapi32.dll")] private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, EntryPoint = "LookupPrivilegeValueW")] private static extern bool LookupPrivilegeValue(string? system, string name, out long luid);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool AdjustTokenPrivileges(IntPtr token, bool disableAll, in Privilege wanted, uint length, IntPtr before, IntPtr returned);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, EntryPoint = "InitiateShutdownW")] private static extern int InitiateShutdown(string? machine, string? message, uint graceSeconds, uint flags, uint reason);
    [DllImport("user32.dll")] private static extern bool ExitWindowsEx(uint flags, uint reason);
}
