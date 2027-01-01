using System;
using System.Windows;
using Bloom.Core;

namespace Bloom.Ui;

/// Where the chat window opens: maximized at first (the taskbar stays in view: maximized inside the work area), else as
/// it was last left. Un-maximized it goes back to its last normal bounds; both are kept across runs (Settings
/// ChatMaximized, ChatBounds). A window the QA pictures make is never placed and keeps nothing.
internal sealed partial class ChatWindow
{
    private bool placed;
    private WindowState shownState = WindowState.Normal;

    /// Opens as last left (before Show): its normal bounds where they still are on a screen, maximized unless it was
    /// left un-maximized.
    public void Place()
    {
        var s = Settings.Current;
        OnMonitor.Place(this, s.ChatBounds, s.ChatMaximized);
        if (s.ChatMaximized) WindowState = WindowState.Maximized;
        shownState = WindowState;
        placed = true;
    }

    /// Back from the taskbar as it was before it went down: maximized or not.
    public void Unminimize()
    {
        if (WindowState == WindowState.Minimized) WindowState = shownState;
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
        var r = Theme.NormalBounds(this);
        if (r.IsEmpty || r.Width <= 0 || r.Height <= 0) return;
        Settings.Current.ChatBounds = new[] { Math.Round(r.Left), Math.Round(r.Top), Math.Round(r.Width), Math.Round(r.Height) };
        Settings.Save();
    }
}
