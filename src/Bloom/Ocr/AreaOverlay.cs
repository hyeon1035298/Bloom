using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Bloom.App;
using Bloom.Native;
using Bloom.Ui;

namespace Bloom.Ocr;

/// The window that lies over one monitor during a pick, with its AreaView: it covers the monitor, takes the keys, and
/// gives the pick up on Esc, a right click, or when another app comes forward.
internal static class AreaOverlay
{
    /// `view` over `mon`, not shown yet; `finish` ends the pick with nothing picked.
    public static Window Over(ScreenRect mon, AreaView view, PickBoard board, Action finish)
    {
        var w = new Window
        {
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            Topmost = true,
            // only the one under the mouse is activated (in Pick): showing the next monitor's one activated would
            // deactivate the first, which reads as "another app came forward" and cancelled Lens at once
            ShowActivated = false,
            Background = Brushes.Black,
            Tag = mon,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -32000,
            Top = -32000,
            Width = 100,
            Height = 100,
            Content = view,
        };
        w.SourceInitialized += (_, _) =>
        {
            IntPtr h = new WindowInteropHelper(w).Handle;
            // Capture has its own UI thread but still shares WPF's renderer. Keep the animated
            // full-screen selection/ink surface off the hardware path without changing other windows.
            if (HwndSource.FromHwnd(h)?.CompositionTarget is { } target)
            {
                target.RenderMode = RenderMode.SoftwareOnly;
                Core.Log.Write($"capture overlay {mon.Width}x{mon.Height} render={target.RenderMode}");
            }
            Glass.ToolWindow(w);
            MonitorCover.Cover(w, mon, Win32.HWND_TOPMOST); // held there on a monitor with another scale too
        };
        w.MouseRightButtonUp += (_, _) =>
        {
            if (board.Drawing is null) finish(); // a stray right click must not throw the drawing away
        };
        w.PreviewKeyDown += (_, e) =>
        {
            if (Takes(e, board, finish)) e.Handled = true;
        };
        w.Deactivated += (_, _) =>
        {
            // another app came forward (Alt+Tab): give up rather than leave a frozen screen behind
            if (!board.Held && !w.IsMouseOver && !IsOurs(Win32.GetForegroundWindow())) finish();
        };
        // closed some other way (Alt+F4): the pick ends too, or Bloom Lens would wait for it until Bloom quits
        w.Closed += (_, _) => finish();
        return w;
    }

    /// Esc gives up; with an area picked, the arrow keys move it by a pixel (held, they repeat) and the rest are the
    /// drawing's. None while the mouse holds the area.
    private static bool Takes(KeyEventArgs e, PickBoard board, Action finish)
    {
        if (e.Key == Key.Escape)
        {
            finish();
            return true;
        }
        if (board.Held || board.Drawing is not { } drawing) return false;
        if (drawing.Dragging) return true;
        if (StepOf(Hotkeys.Pressed(e)) is not { } step) return drawing.HandleKey(e);
        board.Step(step.dx, step.dy);
        return true;
    }

    private static (int dx, int dy)? StepOf(Key key) => key switch
    {
        Key.Left => (-1, 0),
        Key.Right => (1, 0),
        Key.Up => (0, -1),
        Key.Down => (0, 1),
        _ => null,
    };

    private static bool IsOurs(IntPtr hwnd)
    {
        _ = Win32.GetWindowThreadProcessId(hwnd, out uint pid);
        return pid == Environment.ProcessId;
    }
}
