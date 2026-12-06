using System;
using System.Windows;
using Bloom.Core;

namespace Bloom.Ui;

/// Where the chat window opens: maximized at first (the taskbar stays in view: maximized inside the work area), else as
/// it was last left. Un-maximized it goes back to its last normal bounds; both are kept across runs (Settings
/// ChatMaximized, ChatBounds). A window the QA pictures make is never placed and keeps nothing.
internal sealed partial class ChatWindow
{
    /// The least part of the kept bounds that must lie on the screens for them to be used (a monitor unplugged since).
    private const double OnScreenLeast = 120;

    private bool placed;
    private WindowState shownState = WindowState.Normal;

    /// Opens as last left (before Show): its normal bounds where they still are on a screen, maximized unless it was
    /// left un-maximized.
    public void Place()
    {
        var s = Settings.Current;
        if (s.ChatBounds is { Length: 4 } b && OnScreen(b))
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = b[0];
            Top = b[1];
            Width = Math.Max(MinWidth, b[2]);
            Height = Math.Max(MinHeight, b[3]);
        }
        if (s.ChatMaximized) WindowState = WindowState.Maximized;
        shownState = WindowState;
        placed = true;
    }

    /// Back from the taskbar as it was before it went down: maximized or not.
    public void Unminimize()
    {
        if (WindowState == WindowState.Minimized) WindowState = shownState;
    }

    private static bool OnScreen(double[] b)
    {
        double left = Math.Max(b[0], SystemParameters.VirtualScreenLeft), top = Math.Max(b[1], SystemParameters.VirtualScreenTop);
        double right = Math.Min(b[0] + b[2], SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth);
        double bottom = Math.Min(b[1] + b[3], SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight);
        return b[2] > 0 && b[3] > 0 && right - left >= OnScreenLeast && bottom - top >= OnScreenLeast;
    }

    /// Maximized or not, as it is now (minimized leaves it as it was).
    private void KeepState()
    {
        if (WindowState == WindowState.Minimized) return;
        shownState = WindowState;
        if (!placed || Settings.Current.ChatMaximized == (WindowState == WindowState.Maximized)) return;
        Settings.Current.ChatMaximized = WindowState == WindowState.Maximized;
        Settings.Save();
    }

    /// Closing: its normal bounds (those it goes back to when it was maximized or minimized).
    private void KeepBounds()
    {
        if (!placed) return;
        var r = WindowState == WindowState.Normal ? new Rect(Left, Top, ActualWidth, ActualHeight) : RestoreBounds;
        if (r.IsEmpty || r.Width <= 0 || r.Height <= 0) return;
        Settings.Current.ChatBounds = new[] { Math.Round(r.Left), Math.Round(r.Top), Math.Round(r.Width), Math.Round(r.Height) };
        Settings.Save();
    }
}
