using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Threading;

namespace Bloom.App;

/// Whether any of Bloom's windows shows (the launcher, 설정, AI 채팅, documents, Space Cleaner, the tutorial, tools,
/// cards, capture overlays). Every WPF window of the process is followed from its first Loaded on, through a class
/// handler, so no window has to report itself. Capture overlays run on their own STA thread, so the sets are guarded
/// and notifications marshal back to the main UI dispatcher.
internal static class VisibleWindows
{
    private static readonly object gate = new();
    private static readonly HashSet<Window> followed = [];
    private static readonly HashSet<Window> shown = [];
    private static Dispatcher? ui;
    private static bool started;

    /// The first window shown, or the last one hidden or closed: true when one shows now.
    public static event Action<bool>? Changed;

    public static bool Any
    {
        get { lock (gate) return shown.Count > 0; }
    }

    /// The kinds of window that show, for the log ("Launcher, ChatWindow"). Any thread.
    public static string Names
    {
        get { lock (gate) return string.Join(", ", shown.Select(w => w.GetType().Name).Distinct()); }
    }

    /// Once, before the first window is made.
    public static void Start()
    {
        lock (gate)
        {
            if (started) return;
            started = true;
            ui = Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher;
        }
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler(Loaded));
    }

    private static void Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is not Window w) return;
        lock (gate)
        {
            if (!followed.Add(w)) return;
        }
        w.IsVisibleChanged += VisibleChanged;
        w.Closed += Closed;
        Set(w, w.IsVisible);
    }

    private static void VisibleChanged(object sender, DependencyPropertyChangedEventArgs e) => Set((Window)sender, e.NewValue is true);

    private static void Closed(object? sender, EventArgs e)
    {
        if (sender is not Window w) return;
        w.IsVisibleChanged -= VisibleChanged;
        w.Closed -= Closed;
        lock (gate) followed.Remove(w);
        Set(w, false);
    }

    private static void Set(Window w, bool visible)
    {
        if (visible && w is Ui.Launcher { IsShowing: false }) return; // drawing off-screen, not an opening
        bool after;
        Dispatcher? main;
        lock (gate)
        {
            bool before = shown.Count > 0;
            if (visible) shown.Add(w);
            else shown.Remove(w);
            after = shown.Count > 0;
            if (after == before) return;
            main = ui;
        }
        if (main is not null && !main.CheckAccess()) main.BeginInvoke(() => Changed?.Invoke(Any));
        else Changed?.Invoke(after);
    }
}
