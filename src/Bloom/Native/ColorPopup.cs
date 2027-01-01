using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Media;

namespace Bloom.Native;

/// A plain popup of one colour at one alpha (a layered window, not a WPF one): its pixels are physical and its colour is
/// its class's brush, so it spans monitors of any scale and holds no picture of its own in Bloom (a WPF window the size
/// of the screen keeps a surface that size). Over the other windows, never active, in neither Alt+Tab nor the taskbar.
internal static class ColorPopup
{
    /// The popup at `x`, `y`, `w` × `h`, not shown yet; zero when Windows makes none. `clickThrough`: the mouse goes to
    /// what is under it.
    public static IntPtr Make(Color c, int x, int y, int w, int h, byte alpha, bool clickThrough)
    {
        uint ex = WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_LAYERED | (clickThrough ? WS_EX_TRANSPARENT : 0);
        uint style = WS_POPUP | (clickThrough ? WS_DISABLED : 0); // disabled, it is never the one Windows activates next
        IntPtr hwnd = CreateWindowEx(ex, ClassFor(c), null, style, x, y, w, h, IntPtr.Zero, IntPtr.Zero, GetModuleHandle(null), IntPtr.Zero);
        if (hwnd != IntPtr.Zero) SetLayeredWindowAttributes(hwnd, 0, alpha, 2 /* LWA_ALPHA */);
        return hwnd;
    }

    public static void Destroy(ref IntPtr hwnd)
    {
        if (hwnd != IntPtr.Zero) DestroyWindow(hwnd);
        hwnd = IntPtr.Zero;
    }

    // one window class a colour, its brush the background DefWindowProc paints: no window procedure of our own
    private static readonly Dictionary<uint, string> classes = new();

    private static string ClassFor(Color c)
    {
        uint rgb = c.R | ((uint)c.G << 8) | ((uint)c.B << 16);
        if (classes.TryGetValue(rgb, out var name)) return name;
        name = $"Bloom.ColorPopup.{rgb:X6}";
        var wc = new WNDCLASSEX
        {
            cbSize = Marshal.SizeOf<WNDCLASSEX>(),
            lpfnWndProc = NativeLibrary.GetExport(GetModuleHandle("user32.dll"), "DefWindowProcW"),
            hInstance = GetModuleHandle(null),
            hCursor = LoadCursor(IntPtr.Zero, 32512 /* IDC_ARROW */),
            hbrBackground = CreateSolidBrush(rgb),
            lpszClassName = name,
        };
        RegisterClassEx(ref wc);
        classes[rgb] = name;
        return name;
    }

    private const uint WS_POPUP = 0x80000000, WS_DISABLED = 0x08000000, WS_EX_TOPMOST = 0x8, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000, WS_EX_LAYERED = 0x80000, WS_EX_TRANSPARENT = 0x20;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WNDCLASSEX
    {
        public int cbSize;
        public uint style;
        public IntPtr lpfnWndProc;
        public int cbClsExtra, cbWndExtra;
        public IntPtr hInstance, hIcon, hCursor, hbrBackground;
        public string? lpszMenuName;
        public string lpszClassName;
        public IntPtr hIconSm;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern ushort RegisterClassEx(ref WNDCLASSEX wc);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr CreateWindowEx(uint ex, string cls, string? name, uint style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint key, byte alpha, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr LoadCursor(IntPtr inst, int id);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateSolidBrush(uint rgb);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string? name);
}
