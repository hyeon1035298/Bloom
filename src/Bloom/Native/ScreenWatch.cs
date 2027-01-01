using System;
using System.Runtime.InteropServices;

namespace Bloom.Native;

/// Windows' news of the monitors: which there are, and the level of a built-in one.
internal sealed class ScreenWatch : IDisposable
{
    private static readonly Guid PanelLevel = new("aded5e82-b909-4619-9949-f5d71dac0bcb"); // GUID_DEVICE_POWER_POLICY_VIDEO_BRIGHTNESS

    private readonly BroadcastWatch broadcasts;
    private readonly PowerNews onLevel; // held for as long as Windows may call it
    private readonly IntPtr registration;

    /// They run on threads of Windows', also both at once. `changed`: a monitor came, went or moved, or the PC woke: the
    /// monitors have to be opened anew. `panel`: the built-in one has this level now, 0 to 100, also when Bloom set it. It
    /// is told once at the start too, and then also on a PC that has no such monitor.
    public ScreenWatch(Action changed, Action<int> panel)
    {
        broadcasts = new BroadcastWatch((message, w, _) =>
        {
            if (Changed(message, (long)w)) changed();
        });
        onLevel = (_, kind, setting) =>
        {
            // POWERBROADCAST_SETTING: a Guid, the length of the data, the data
            if (kind == PowerSettingChange && Marshal.ReadInt32(setting, 16) >= sizeof(int)) panel(Math.Clamp(Marshal.ReadInt32(setting, 20), 0, 100));
            return 0;
        };
        var how = new Subscription { Callback = Marshal.GetFunctionPointerForDelegate(onLevel) };
        if (PowerSettingRegisterNotification(PanelLevel, 2 /* DEVICE_NOTIFY_CALLBACK */, how, out registration) != 0) registration = IntPtr.Zero;
    }

    internal static bool Changed(int message, long what)
    {
        const int WM_DISPLAYCHANGE = 0x007E, WM_POWERBROADCAST = 0x0218, PBT_APMRESUMEAUTOMATIC = 0x12;
        return message == WM_DISPLAYCHANGE || message == WM_POWERBROADCAST && what == PBT_APMRESUMEAUTOMATIC;
    }

    public void Dispose()
    {
        if (registration != IntPtr.Zero) _ = PowerSettingUnregisterNotification(registration);
        broadcasts.Dispose();
        GC.KeepAlive(onLevel);
    }

    private const int PowerSettingChange = 0x8013; // PBT_POWERSETTINGCHANGE

    private delegate int PowerNews(IntPtr context, int kind, IntPtr setting);

    [StructLayout(LayoutKind.Sequential)]
    private struct Subscription // DEVICE_NOTIFY_SUBSCRIBE_PARAMETERS
    {
        public IntPtr Callback, Context;
    }

    [DllImport("powrprof.dll")] private static extern int PowerSettingRegisterNotification(in Guid setting, int flags, in Subscription recipient, out IntPtr registration);
    [DllImport("powrprof.dll")] private static extern int PowerSettingUnregisterNotification(IntPtr registration);
}
