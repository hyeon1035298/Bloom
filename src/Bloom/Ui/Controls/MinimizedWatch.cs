using System;
using System.Windows;

namespace Bloom.Ui;

/// Whether the window an element is in is minimized, and a call when that changes. IsVisible stays true under a
/// minimized window, so a picture that plays only while it is on screen (AddonArt, AnimatedPicture) asks here as well:
/// its timer would keep waking the UI thread for a window nobody sees.
internal sealed class MinimizedWatch
{
    private readonly FrameworkElement element;
    private readonly EventHandler changed;
    private Window? window;

    /// `changed` runs on the UI thread when the element's window is minimized or brought back.
    public MinimizedWatch(FrameworkElement element, Action changed)
    {
        this.element = element;
        this.changed = (_, _) => changed();
        element.Loaded += (_, _) => Follow(Window.GetWindow(element));
        element.Unloaded += (_, _) => Follow(null);
    }

    public bool Minimized => Window.GetWindow(element)?.WindowState == WindowState.Minimized;

    // the window is listened to only while the element is in it: one taken out of its window leaves nothing on it
    private void Follow(Window? now)
    {
        if (ReferenceEquals(window, now)) return;
        if (window is not null) window.StateChanged -= changed;
        window = now;
        if (window is not null) window.StateChanged += changed;
    }
}
