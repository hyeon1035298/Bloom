using System;
using System.Linq;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Bloom.Native;
using Bloom.Ocr;

namespace Bloom.Ui;

/// The recording mode's plain backdrop (Core.Demo): one colour, the promo pictures' base, over the whole monitor the
/// launcher opens on (`--display=N`, else the one under the mouse at start). It sits under Bloom's windows and never
/// takes the focus, so neither the desktop nor the windows behind the glass show in a recording. Gone with Bloom.
internal sealed class DemoBackdrop : Window
{
    private readonly int? display;

    public DemoBackdrop(int? display)
    {
        this.display = display;
        Title = "Bloom";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Background = new SolidColorBrush(Color.FromRgb(0x1A, 0x14, 0x16));
        Left = Top = -32000;
        Width = Height = 1;
        SourceInitialized += (_, _) =>
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            long ex = Win32.GetWindowLongPtr(hwnd, Win32.GWL_EXSTYLE).ToInt64();
            Win32.SetWindowLongPtr(hwnd, Win32.GWL_EXSTYLE, new IntPtr(ex | Win32.WS_EX_NOACTIVATE | Win32.WS_EX_TOOLWINDOW)); // no focus, no Alt+Tab
            var info = new Win32.MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<Win32.MONITORINFO>() };
            if (!Win32.GetMonitorInfo(Monitor(), ref info)) return;
            var r = info.rcMonitor;
            MonitorCover.Cover(this, new ScreenRect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top), Win32.HWND_NOTOPMOST);
        };
    }

    /// The monitor to cover: `--display=N`'s, else the one under the mouse.
    private IntPtr Monitor()
    {
        if (display is { } d && Launcher.Monitors() is { Count: > 0 } mons) return d >= 1 && d <= mons.Count ? mons[d - 1] : mons.First();
        Win32.GetCursorPos(out var p);
        return Win32.MonitorFromPoint(p, Win32.MONITOR_DEFAULTTONEAREST);
    }
}
