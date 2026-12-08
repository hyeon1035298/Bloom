using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using Bloom.Core;
using Bloom.Native;

namespace Bloom.Ocr;

/// The mouse wheel turned anywhere on the screen, with the pointer's place: the translation windows take their covers
/// off while the page under them scrolls. Raw input to a message-only window of its own, registered while anyone
/// listens (a process has one registration for the mouse, so the windows share it); every mouse event comes in while it
/// is, and all but the wheel's are dropped at the header.
internal static class WheelWatch
{
    private static readonly List<Action<Win32.POINT, int>> listeners = new();
    private static HwndSource? sink;

    /// `turned` gets the pointer's place (physical pixels) and the turn (120 a notch, either wheel) on the UI thread.
    public static void Add(Action<Win32.POINT, int> turned)
    {
        listeners.Add(turned);
        if (sink is not null) return;
        sink = new HwndSource(new HwndSourceParameters("Bloom wheel") { ParentWindow = new IntPtr(-3) }); // HWND_MESSAGE
        sink.AddHook(OnMessage);
        if (!Register(sink.Handle, Win32.RIDEV_INPUTSINK))
        {
            Log.Write($"wheel watch: raw input not registered ({Marshal.GetLastWin32Error()})");
            Stop();
        }
    }

    public static void Remove(Action<Win32.POINT, int> turned)
    {
        listeners.Remove(turned);
        if (listeners.Count == 0) Stop();
    }

    private static void Stop()
    {
        if (sink is null) return;
        Register(IntPtr.Zero, Win32.RIDEV_REMOVE);
        sink.RemoveHook(OnMessage);
        sink.Dispose();
        sink = null;
    }

    private static bool Register(IntPtr target, uint flags) =>
        Win32.RegisterRawInputDevices(new[] { new Win32.RAWINPUTDEVICE { usUsagePage = 1, usUsage = 2, dwFlags = flags, hwndTarget = target } }, 1, (uint)Marshal.SizeOf<Win32.RAWINPUTDEVICE>());

    private static unsafe IntPtr OnMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != Win32.WM_INPUT) return IntPtr.Zero;
        // RAWINPUTHEADER (type, size, device, wParam) then RAWMOUSE: flags, 2 bytes of padding, button flags, button data
        int header = 8 + 2 * IntPtr.Size;
        byte* data = stackalloc byte[64];
        uint size = 64;
        if (Win32.GetRawInputData(lParam, Win32.RID_INPUT, data, ref size, (uint)header) == uint.MaxValue) return IntPtr.Zero;
        if (*(uint*)data != Win32.RIM_TYPEMOUSE || size < header + 8) return IntPtr.Zero;
        ushort flags = *(ushort*)(data + header + 4);
        if ((flags & (Win32.RI_MOUSE_WHEEL | Win32.RI_MOUSE_HWHEEL)) == 0) return IntPtr.Zero;
        int turn = Math.Abs((int)*(short*)(data + header + 6));
        Win32.GetCursorPos(out var at);
        foreach (var l in listeners.ToArray()) l(at, turn);
        return IntPtr.Zero;
    }
}
