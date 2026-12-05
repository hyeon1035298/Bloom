using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace Bloom.Ui;

/// A window whose surface was see-through once (이슬's glass: a transparent composition background, WindowChrome's
/// glass frame) keeps drawing its words in grey for the rest of its life: WPF never takes the surface's alpha back
/// (measured on 설정: the colour fringes stayed off after the background was opaque again, after hiding and showing
/// it and after a render mode change). Back in the default style, whose surfaces are opaque, every element of such a
/// window asks for ClearType again (RenderOptions.ClearTypeHint), the ones it loads later too (a page, a list row);
/// each layer (a fade, a scrolled clip) goes by its own element's hint. Entering 이슬 again takes the hints off.
/// The fallback for where FreshSurface can't make the surface anew: ClearType over a surface with alpha still lands a
/// few levels off the words of a window opened opaque.
internal static class ClearTypeBack
{
    private static readonly HashSet<Window> windows = [];
    private static bool hooked;

    /// `w` is opaque again after 이슬: ClearType on everything in it, now and as it loads more.
    public static void Restore(Window w)
    {
        if (!windows.Add(w)) return;
        if (!hooked)
        {
            hooked = true;
            EventManager.RegisterClassHandler(typeof(FrameworkElement), FrameworkElement.LoadedEvent, new RoutedEventHandler(Loaded), true);
        }
        w.Closed += Closed;
        Walk(w, ClearTypeHint.Enabled);
    }

    /// `w` goes see-through again (이슬): its words grey over the glass, as WPF draws them there.
    public static void Forget(Window w)
    {
        if (!windows.Remove(w)) return;
        w.Closed -= Closed;
        Walk(w, null);
    }

    private static void Closed(object? sender, System.EventArgs e)
    {
        if (sender is Window w) windows.Remove(w);
    }

    private static void Loaded(object sender, RoutedEventArgs e)
    {
        if (windows.Count == 0 || sender is not FrameworkElement f) return;
        if (Window.GetWindow(f) is { } w && windows.Contains(w)) RenderOptions.SetClearTypeHint(f, ClearTypeHint.Enabled);
    }

    /// The hint on `d` and everything under it; null: cleared.
    private static void Walk(DependencyObject d, ClearTypeHint? hint)
    {
        if (hint is { } on) RenderOptions.SetClearTypeHint(d, on);
        else d.ClearValue(RenderOptions.ClearTypeHintProperty);
        int n = VisualTreeHelper.GetChildrenCount(d);
        for (int i = 0; i < n; i++) Walk(VisualTreeHelper.GetChild(d, i), hint);
    }
}
