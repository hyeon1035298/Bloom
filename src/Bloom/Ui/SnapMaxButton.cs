using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Bloom.Native;

namespace Bloom.Ui;

/// A maximize button a window draws itself that Windows still takes for one: Windows' hit test over it answers
/// HTMAXBUTTON, so Windows 11 shows its snap layouts there, and its hover and click come as non-client mouse messages.
/// A click is a press and a release both on it: a press that ends or moves elsewhere is no click. It is the maximize button
/// of WindowButtons (a document window's head, the settings and AI chat windows).
internal sealed class SnapMaxButton
{
    private readonly Window window;
    private readonly Func<FrameworkElement?> button;
    private readonly Action click;
    private readonly Action<bool> hover;
    private HwndSource? source;
    private bool over, pressed;

    /// `button`: the button now (null while the window has none);
    /// `click` maximizes or restores; `hover` lights it while the mouse is on it.
    public SnapMaxButton(Window window, Func<FrameworkElement?> button, Action click, Action<bool> hover)
    {
        this.window = window;
        this.button = button;
        this.click = click;
        this.hover = hover;
    }

    /// Hooks the window's messages, again if it was hooked: the last hook is asked first, so this goes after
    /// WindowChrome's (which answers the hit test itself) each time a chrome is put on the window.
    public void Attach()
    {
        Detach();
        IntPtr hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return; // closed since this was asked for
        source = HwndSource.FromHwnd(hwnd);
        source?.AddHook(WndProc);
    }

    /// Lets the window's messages go (a window with Windows' own caption buttons again).
    public void Detach()
    {
        source?.RemoveHook(WndProc);
        source = null;
        over = pressed = false;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (button() is null) return IntPtr.Zero; // none now: Windows' own caption buttons, if any, are left to Windows
        bool onMax = wParam.ToInt64() == Win32.HTMAXBUTTON; // not ToInt32: a 64-bit wParam (a wheel turned down) overflows it
        switch (msg)
        {
            case Win32.WM_NCHITTEST when Over(lParam):
                handled = true;
                return new IntPtr(Win32.HTMAXBUTTON);
            case Win32.WM_NCMOUSEMOVE:
                Hover(onMax);
                if (!onMax) pressed = false;
                break;
            case Win32.WM_NCMOUSELEAVE:
                Hover(false);
                pressed = false;
                break;
            case Win32.WM_NCLBUTTONDOWN:
                pressed = onMax;
                if (!onMax) break;
                handled = true; // not Windows' own button tracking
                return IntPtr.Zero;
            case Win32.WM_NCLBUTTONUP:
                bool clicked = onMax && pressed;
                pressed = false;
                if (!onMax) break;
                handled = true;
                Hover(false);
                if (clicked) (ClickForQa ?? click)();
                return IntPtr.Zero;
        }
        return IntPtr.Zero;
    }

    /// The point of a WM_NCHITTEST (screen pixels) is on the button.
    private bool Over(IntPtr lParam)
    {
        if (button() is not { IsVisible: true } b) return false;
        long v = lParam.ToInt64();
        var p = new Point((short)(v & 0xFFFF), (short)((v >> 16) & 0xFFFF));
        var a = b.PointToScreen(new Point(0, 0));
        var c = b.PointToScreen(new Point(b.ActualWidth, b.ActualHeight));
        return p.X >= Math.Min(a.X, c.X) && p.X < Math.Max(a.X, c.X) && p.Y >= Math.Min(a.Y, c.Y) && p.Y < Math.Max(a.Y, c.Y);
    }

    private void Hover(bool on)
    {
        if (on && !over)
        {
            var track = new Win32.TRACKMOUSEEVENT { cbSize = Marshal.SizeOf<Win32.TRACKMOUSEEVENT>(), dwFlags = Win32.TME_LEAVE | Win32.TME_NONCLIENT, hwndTrack = new WindowInteropHelper(window).Handle };
            Win32.TrackMouseEvent(ref track); // WM_NCMOUSELEAVE once the mouse goes
        }
        over = on;
        hover(on);
    }

    /// QA: called for a click instead of maximizing (a test window is never maximized: that would bring it in front).
    internal Action? ClickForQa;

    /// QA: the button's middle in screen pixels (null while there is none).
    internal Point? MiddleForQa() => button() is { IsVisible: true } b ? b.PointToScreen(new Point(b.ActualWidth / 2, b.ActualHeight / 2)) : null;

    /// QA: what Windows' hit test answers at the button's middle (HTMAXBUTTON expected), 0 while there is none.
    internal int HitForQa() => MiddleForQa() is { } m ? HitAt(new WindowInteropHelper(window).Handle, m) : 0;

    /// QA: what the window's hit test answers at a screen point.
    internal static int HitAt(IntPtr hwnd, Point screen)
    {
        IntPtr lp = new(((int)screen.Y << 16) | ((int)screen.X & 0xFFFF));
        return Win32.SendMessage(hwnd, (uint)Win32.WM_NCHITTEST, IntPtr.Zero, lp).ToInt32();
    }
}
