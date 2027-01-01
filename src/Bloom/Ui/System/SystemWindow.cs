using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Bloom.App;
using Bloom.Native;

namespace Bloom.Ui;

/// The system window: the PC's networks, sound, screens and power at hand, over everything until it loses the front. It is
/// kept at one size as pages change, standing at what it was opened from.
internal sealed class SystemWindow : Window
{
    /// What stays free between it and the edges of the screen, or what it was opened from.
    private const double Edge = 12;

    private readonly SystemPages pages;
    private readonly PopupMenu menu = new();
    private readonly SystemView view;
    private readonly SmoothBorder frame;
    private Win32.RECT? near;
    private Win32.POINT? middle; // of the monitor it is on: a point there
    private bool fitting, closing;

    /// `run` and `save`: SystemContext.
    public SystemWindow(PcState pc, SystemPage page, Action<string> run, Action save)
    {
        Title = Tr("시스템", "System");
        GlassFrame.Prepare(this, moves: false);
        ShowInTaskbar = false;
        ShowActivated = false; // whoever opens it brings it to the front
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = Top = -32000; // until it is placed
        pages = new SystemPages(pc);
        pages.Show(page);
        view = new SystemView(new SystemContext(pages, pc, menu, Shut, run, save));
        Content = frame = new SmoothBorder { Child = view, LayoutTransform = Theme.Zoom };
        SourceInitialized += (_, _) =>
        {
            Glass.ToolWindow(this);
            Paint();
            Glass.CloakFirstFrame(this);
        };
        Theme.Changed += Paint;
        PreviewKeyDown += OnKey;
        Deactivated += (_, _) =>
        {
            if (closing) return;
            LeftAt = Win32.GetTickCount();
            Dispatcher.BeginInvoke(Shut, DispatcherPriority.Input); // not in the middle of the change of windows
        };
        DpiChanged += (_, _) => FitSoon();
        Closed += (_, _) =>
        {
            Theme.Changed -= Paint;
            pages.Hide();
        };
    }

    /// The tick (GetTickCount) at which another window took the front from it; null: it closed another way.
    public uint? LeftAt { get; private set; }

    /// Puts it on the screen. `at`: what it is opened from, in pixels of the screen; null: the taskbar's corner of the
    /// monitor the pointer is on.
    public void Open(Win32.RECT? at)
    {
        near = at;
        new WindowInteropHelper(this).EnsureHandle();
        Fit();
        Show();
    }

    /// Another page, and another place, while it is open.
    public void Go(SystemPage page, Win32.RECT? at)
    {
        if (at is not null) (near, middle) = (at, null);
        pages.Show(page);
        FitSoon();
    }

    public void Shut()
    {
        if (closing) return;
        closing = true;
        menu.Close();
        Close();
    }

    private void Paint() => GlassFrame.Paint(this, frame);

    private void OnKey(object sender, KeyEventArgs e)
    {
        var key = Hotkeys.Pressed(e);
        if (menu.IsOpen)
        {
            e.Handled = menu.HandleKey(key);
            return;
        }
        if (key == Key.Escape)
        {
            if (!pages.Escape()) Shut();
            e.Handled = true;
        }
        else if (Keyboard.Modifiers == ModifierKeys.None) e.Handled = view.Take(key);
    }

    // ── its size and place ──────────────────────────────────────────────────────────────────────
    private void FitSoon()
    {
        if (fitting) return;
        fitting = true;
        Dispatcher.BeginInvoke(Fit, DispatcherPriority.DataBind); // once for all that changed, before it is drawn
    }

    private void Fit()
    {
        fitting = false;
        if (closing) return;
        IntPtr handle = new WindowInteropHelper(this).Handle;
        if (middle is null) middle = near is { } at ? new Win32.POINT { X = (at.Left + at.Right) / 2, Y = (at.Top + at.Bottom) / 2 } : Pointer();
        IntPtr monitor = Win32.MonitorFromPoint(middle.Value, Win32.MONITOR_DEFAULTTONEAREST);
        var info = new Win32.MONITORINFO { cbSize = Marshal.SizeOf<Win32.MONITORINFO>() };
        if (handle == IntPtr.Zero || !Win32.GetMonitorInfo(monitor, ref info)) return;
        var work = info.rcWork;
        double scale = Win32.GetDpiForMonitor(monitor, 0, out uint dpi, out _) == 0 ? dpi / 96.0 : 1;
        int edge = (int)Math.Round(Edge * scale);

        // The head and foot stay in sight. A long page scrolls in the space between them.
        double unit = Theme.Scale * scale;
        int width = (int)Math.Ceiling((SystemLines.Width + frame.BorderThickness.Left + frame.BorderThickness.Right) * unit);
        int height = Math.Min((int)Math.Ceiling((SystemLines.Height + frame.BorderThickness.Top + frame.BorderThickness.Bottom) * unit), work.Bottom - work.Top - 2 * edge);
        var (left, top) = SystemPlace.At(width, height, work, near, edge, TaskbarEdge.AtTop(monitor));
        // twice where it comes from a monitor with another scale: Windows changes its size on the way
        for (int pass = 0; pass < 2; pass++)
        {
            if (Win32.GetWindowRect(handle, out var now) && (now.Left, now.Top, now.Right - now.Left, now.Bottom - now.Top) == (left, top, width, height)) break;
            Win32.SetWindowPos(handle, IntPtr.Zero, left, top, width, height, Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE);
        }
    }

    private static Win32.POINT Pointer()
    {
        Win32.GetCursorPos(out var at);
        return at;
    }
}
