using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Bloom.Native;

namespace Bloom.Ui;

/// One of 작업표시줄 꾸미기's windows: see-through, on top, placed in screen pixels. The taskbar and its island come to the
/// front as they change, so one that lies on them is put back over them each second and whenever it is placed; the others
/// once another program's topmost window lies over them. The pointer
/// on it does not bring a hidden taskbar out (PillTaskbar.HoldReveal), so the island stays while it is being changed.
internal abstract partial class TaskbarEditPane : Window
{
    private const string HoldRevealProp = "PillTaskbar.HoldReveal";
    private const uint GwHwndPrev = 3;

    private readonly DispatcherTimer raise = new() { Interval = TimeSpan.FromSeconds(1) };
    private Int32Rect? place;

    /// `takesKeys`: a press on it gives it the keyboard; without it the window never becomes the active one. `overTaskbar`:
    /// it lies on the taskbar and stays over it.
    protected TaskbarEditPane(bool takesKeys, bool overTaskbar)
    {
        Title = Tr("작업표시줄 꾸미기", "Customize the taskbar"); // for a screen reader; nothing shows it
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = takesKeys;
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = -32000;
        Top = -32000;
        UseLayoutRounding = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        SourceInitialized += (_, _) =>
        {
            Glass.ToolWindow(this);
            if (!takesKeys)
                Win32.SetWindowLongPtr(Handle, Win32.GWL_EXSTYLE, new IntPtr(Win32.GetWindowLongPtr(Handle, Win32.GWL_EXSTYLE).ToInt64() | Win32.WS_EX_NOACTIVATE));
            SetProp(Handle, HoldRevealProp, new IntPtr(1));
            Put();
            raise.Start();
        };
        raise.Tick += (_, _) =>
        {
            if (overTaskbar || Covered()) Win32.SetWindowPos(Handle, Win32.HWND_TOPMOST, 0, 0, 0, 0, Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE);
        };
        Closing += (_, _) => RemoveProp(Handle, HoldRevealProp);
        Closed += (_, _) => raise.Stop();
        // moved onto a monitor of another scale, WPF resizes it by the ratio: put back where it belongs
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(Put);
    }

    protected IntPtr Handle => new WindowInteropHelper(this).Handle;

    /// Moves it there (screen pixels), over the taskbar, without taking the front.
    protected void PlaceAt(Int32Rect to)
    {
        place = to;
        Put();
    }

    private void Put()
    {
        if (place is not { } p || Handle == IntPtr.Zero) return;
        Win32.SetWindowPos(Handle, Win32.HWND_TOPMOST, p.X, p.Y, p.Width, p.Height, Win32.SWP_NOACTIVATE);
    }

    /// Another program's window that takes the pointer lies over some of it.
    private bool Covered()
    {
        if (place is not { } p) return false;
        for (IntPtr h = Win32.GetWindow(Handle, GwHwndPrev); h != IntPtr.Zero; h = Win32.GetWindow(h, GwHwndPrev))
        {
            if (!Win32.IsWindowVisible(h) || (Win32.GetWindowLongPtr(h, Win32.GWL_EXSTYLE).ToInt64() & Win32.WS_EX_TRANSPARENT) != 0
                || !Win32.GetWindowRect(h, out var r) || r.Right <= p.X || r.Bottom <= p.Y || r.Left >= p.X + p.Width || r.Top >= p.Y + p.Height) continue;
            _ = Win32.GetWindowThreadProcessId(h, out uint owner);
            if (owner != (uint)Environment.ProcessId) return true;
        }
        return false;
    }

    /// The monitor most of `rect` is on: all of it, and its work area (screen pixels).
    protected static (Int32Rect whole, Int32Rect work) MonitorOf(Int32Rect rect)
    {
        IntPtr monitor = Win32.MonitorFromPoint(new Win32.POINT { X = rect.X + rect.Width / 2, Y = rect.Y + rect.Height / 2 }, Win32.MONITOR_DEFAULTTONEAREST);
        var info = new Win32.MONITORINFO { cbSize = Marshal.SizeOf<Win32.MONITORINFO>() };
        Win32.GetMonitorInfo(monitor, ref info);
        static Int32Rect Box(Win32.RECT r) => new(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
        return (Box(info.rcMonitor), Box(info.rcWork));
    }

    [LibraryImport("user32.dll", EntryPoint = "SetPropW", StringMarshalling = StringMarshalling.Utf16)][return: MarshalAs(UnmanagedType.Bool)] private static partial bool SetProp(IntPtr hwnd, string name, IntPtr data);
    [LibraryImport("user32.dll", EntryPoint = "RemovePropW", StringMarshalling = StringMarshalling.Utf16)] private static partial IntPtr RemoveProp(IntPtr hwnd, string name);
}
