using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace Bloom.Native;

/// A monitor on a cable, spoken to over DDC/CI. The desktop can be shown on several alike: the first one answers for all,
/// and all of them are set.
internal sealed class DdcScreen : BrightScreen
{
    private const byte Brightness = 0x10; // its code in the monitors' standard (MCCS)
    /// The standard's pause between two messages; one that came too early is lost, and the second gets through.
    private const int PauseMs = 50;

    private PhysicalMonitor[] monitors = [];
    /// The highest level it can have, asked once.
    private uint? most;
    private bool useless;

    public DdcScreen(MonitorNames.Screen screen) : base(screen.Id, screen.Name, builtIn: false, screen.Primary)
    {
        IntPtr place = Win32.MonitorFromPoint(new Win32.POINT { X = screen.X, Y = screen.Y }, Win32.MONITOR_DEFAULTTONEAREST);
        if (!GetNumberOfPhysicalMonitorsFromHMONITOR(place, out uint count) || count == 0) return;
        var found = new PhysicalMonitor[count];
        if (GetPhysicalMonitorsFromHMONITOR(place, count, found)) monitors = found;
    }

    public override int? Read()
    {
        if (Ask() is not { } level) return null;
        most = level.Most;
        return PercentOf(level.Value, level.Most);
    }

    public override bool Set(int percent)
    {
        most ??= Ask()?.Most;
        if (most is not { } highest) return false;
        uint value = RawOf(Math.Clamp(percent, 0, 100), highest);
        bool set = false;
        foreach (var monitor in monitors)
        {
            Thread.Sleep(PauseMs);
            bool sent = SetVCPFeature(monitor.Handle, Brightness, value);
            if (!sent)
            {
                Thread.Sleep(PauseMs);
                sent = SetVCPFeature(monitor.Handle, Brightness, value);
            }
            set |= sent;
        }
        return set;
    }

    private (uint Value, uint Most)? Ask()
    {
        if (monitors.Length == 0) return null;
        if (AskOnce() is { } level) return level;
        Thread.Sleep(PauseMs);
        return AskOnce();
    }

    private (uint Value, uint Most)? AskOnce()
    {
        bool answered = GetVCPFeatureAndVCPFeatureReply(monitors[0].Handle, Brightness, IntPtr.Zero, out uint value, out uint highest);
        useless = answered && highest == 0;
        return answered && highest > 0 ? (value, highest) : null;
    }

    public override bool IsUseless => useless;

    internal static int PercentOf(uint value, uint most) => (int)(((ulong)Math.Min(value, most) * 100 + most / 2) / most);

    internal static uint RawOf(int percent, uint most) => (uint)(((ulong)percent * most + 50) / 100);

    public override void Dispose()
    {
        if (monitors.Length > 0) DestroyPhysicalMonitors((uint)monitors.Length, monitors);
        monitors = [];
        base.Dispose();
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 1)]
    private struct PhysicalMonitor
    {
        public IntPtr Handle;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
    }

    [DllImport("dxva2.dll")] private static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr monitor, out uint count);
    [DllImport("dxva2.dll")] private static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr monitor, uint count, [Out] PhysicalMonitor[] monitors);
    [DllImport("dxva2.dll")] private static extern bool DestroyPhysicalMonitors(uint count, [In] PhysicalMonitor[] monitors);
    [DllImport("dxva2.dll")] private static extern bool GetVCPFeatureAndVCPFeatureReply(IntPtr monitor, byte code, IntPtr type, out uint value, out uint most);
    [DllImport("dxva2.dll")] private static extern bool SetVCPFeature(IntPtr monitor, byte code, uint value);
}
