using System;
using System.Runtime.InteropServices;

namespace Bloom.Native;

/// WPF reports tier zero when software rendering is requested. Ask the display driver model about
/// this monitor, without loading a 3D driver into the launcher just to find out if it has one.
internal static unsafe class DisplayAdapter
{
    private const int NameLength = 32;
    private const uint AdapterType = 15, RenderSupported = 1, SoftwareDevice = 4;

    public static bool Accelerated(nint hwnd)
    {
        var monitor = new Monitor { Info = new Win32.MONITORINFO { cbSize = sizeof(Monitor) } };
        if (!GetMonitorInfoW(Win32.MonitorFromWindow(hwnd, Win32.MONITOR_DEFAULTTONEAREST), &monitor)) return false;
        Open adapter = default;
        new ReadOnlySpan<char>(monitor.Device, NameLength).CopyTo(new Span<char>(adapter.Device, NameLength));
        if (D3DKMTOpenAdapterFromGdiDisplayName(&adapter) != 0) return false;
        try
        {
            uint flags = 0;
            var query = new Query { Handle = adapter.Handle, Type = AdapterType, Data = &flags, Size = sizeof(uint) };
            return D3DKMTQueryAdapterInfo(&query) == 0 && (flags & (RenderSupported | SoftwareDevice)) == RenderSupported;
        }
        finally { _ = D3DKMTCloseAdapter(&adapter.Handle); }
    }

    // MONITORINFOEXW, D3DKMT_OPENADAPTERFROMGDIDISPLAYNAME and D3DKMT_QUERYADAPTERINFO.
    [StructLayout(LayoutKind.Sequential)]
    private struct Monitor
    {
        public Win32.MONITORINFO Info;
        public fixed char Device[NameLength];
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Open
    {
        public fixed char Device[NameLength];
        public uint Handle, LuidLow, LuidHigh, Source;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Query
    {
        public uint Handle, Type;
        public uint* Data;
        public uint Size;
    }

    [DllImport("user32.dll", ExactSpelling = true)] private static extern bool GetMonitorInfoW(nint monitor, Monitor* info);
    [DllImport("gdi32.dll")] private static extern int D3DKMTOpenAdapterFromGdiDisplayName(Open* adapter);
    [DllImport("gdi32.dll")] private static extern int D3DKMTQueryAdapterInfo(Query* query);
    [DllImport("gdi32.dll")] private static extern int D3DKMTCloseAdapter(uint* handle);
}
