using System;
using System.Collections.Generic;
using System.Windows;

namespace Bloom.Ocr;

/// Where the bar goes beside a picked area (DIPs in the overlay): the main plane next to the area, the drawing tools on
/// its far side. The place has room for both whether or not the tools show, so the bar doesn't move as they open or fold.
internal readonly record struct BarPlace(double X, double Main, double Tools)
{
    /// From the area to the bar, and between the bar's two planes.
    public const double Gap = 12, Between = 6;

    /// From the bar to the edges of the screen, to the island and to the area's label.
    private const double Edge = 8;

    /// Below the area, above it (over its label), or inside its bottom, the first place that is on the screen and clear of
    /// `keepOff`, which is stepped over when it is in the way everywhere. When none is clear, the first on the screen.
    /// `main` is the main plane's size, `tools` the height of the drawing tools.
    public static BarPlace At(Rect sel, Size room, Size main, double tools, IReadOnlyList<Rect> keepOff)
    {
        var seen = Rect.Intersect(sel, new Rect(room));
        if (seen.IsEmpty) seen = sel;
        double x = Math.Clamp(seen.X + (seen.Width - main.Width) / 2, Edge, Math.Max(Edge, room.Width - main.Width - Edge));
        double whole = main.Height + Between + tools;
        double inside = Math.Max(Edge, Math.Min(sel.Bottom, room.Height) - Gap - whole);
        var tops = new List<double> { sel.Bottom + Gap, sel.Top - AreaLabel.Over - Edge - whole, inside };
        foreach (var k in keepOff) tops.Add(k.Top - Edge - whole);

        bool Fits(double top) => top >= Edge && top + whole <= room.Height - Edge;
        bool Clear(double top)
        {
            foreach (var k in keepOff)
                if (k.IntersectsWith(new Rect(x, top, main.Width, whole))) return false;
            return true;
        }
        double at = tops.FindIndex(t => Fits(t) && Clear(t)) is >= 0 and var clear ? tops[clear] : tops.FindIndex(t => Fits(t)) is >= 0 and var fits ? tops[fits] : inside;
        // under the area the tools are the lower plane; over it, or inside its bottom, the upper one
        return at >= sel.Bottom ? new(x, at, at + main.Height + Between) : new(x, at + tools + Between, at);
    }
}
