using System.Collections.Generic;
using System.Windows;

namespace Bloom.Search;

/// The monitors and the window to move as they are now, in the desktop's pixels: what the layout view draws, and where
/// each layout puts the window on them (as WindowLayout.Apply does it).
internal sealed record LayoutPlan(IReadOnlyList<LayoutPlan.Screen> Screens, LayoutPlan.Moving? Window)
{
    /// A monitor: all of it, and the part the taskbar leaves free.
    internal readonly record struct Screen(Rect Bounds, Rect Work);

    /// The window: where it is seen (null while minimized), its place while neither maximized nor minimized, and the
    /// monitor it is on.
    internal sealed record Moving(Rect? Now, Rect Normal, bool Maximized, int On);

    /// Where layout `l` puts the window: the monitor and the place on the desktop; null where it does nothing (the next
    /// screen with one connected, a size to go back to with no window). With no window, the place on the first monitor.
    public (int On, Rect Box)? Goes(Layout l)
    {
        if (Screens.Count == 0) return null;
        int on = Window?.On ?? 0;
        var work = Screens[on].Work;
        var size = Window?.Normal ?? WindowLayout.Share(work, l.X, l.Y, l.W, l.H);
        switch (l.Kind)
        {
            case "topmost":
                return null; // no move: the picture shows the window as it stands
            case "max":
                return (on, work);
            case "restore":
                return Window is null ? null : (on, size);
            case "center":
                return (on, WindowLayout.Centred(work, size.Size));
            case "next":
                if (Screens.Count < 2) return null;
                int next = (on + 1) % Screens.Count;
                return (next, Window is not { Maximized: false } ? Screens[next].Work : WindowLayout.Carried(size, work, Screens[next].Work));
            default:
                return (on, WindowLayout.Share(work, l.X, l.Y, l.W, l.H));
        }
    }

    /// Two made-up monitors and a window, where nothing of this PC may show (--demo).
    public static readonly LayoutPlan Sample = new(
        [new(new(0, 0, 2560, 1440), new(0, 0, 2560, 1392)), new(new(2560, 360, 1920, 1080), new(2560, 360, 1920, 1032))],
        new(new Rect(820, 180, 1360, 940), new Rect(820, 180, 1360, 940), false, 0));
}
