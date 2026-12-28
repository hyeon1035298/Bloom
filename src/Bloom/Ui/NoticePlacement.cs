using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using Bloom.Native;

namespace Bloom.Ui;

/// Where the notice window goes, as pure arithmetic in DIPs (no window, no screen). A place is a pair of fractions of
/// the room the work area leaves the window: x 0 is against the left edge, 1 against the right, 0.5 centred, and y the
/// same from top to bottom. So a place keeps its meaning when the screen, the card size or the number of cards
/// changes. The six named spots of 설정 > 알림 are six such pairs; a dragged place is `free` with its own pair.
internal static class NoticePlacement
{
    /// From each edge of the work area.
    public const double Edge = 4;

    /// How near (DIP) a dragged window must come to a centre line or an edge to stick to it.
    public const double Reach = 12;

    /// Between the island and the window under it; the window's own transparent margin adds to it, so the card shows
    /// as far under the island as it does under the screen's top edge.
    public const double IslandGap = 4;

    /// The island is never taller than this (60 at most, plus room); a taller region is the island turning into or
    /// out of the taskbar, and only its band at the screen's edge is the island.
    public const double IslandTallest = 64;

    /// A taskbar showing no more than this (DIP) at the edge is one hidden there (auto-hide leaves a sliver).
    public const double TaskbarSliver = 8;

    public static readonly (string Id, double X, double Y)[] Spots =
    {
        ("top-left", 0, 0), ("top-center", 0.5, 0), ("top-right", 1, 0),
        ("bottom-left", 0, 1), ("bottom-center", 0.5, 1), ("bottom-right", 1, 1),
    };

    /// The spot that follows the taskbar: centred at the taskbar's edge, top when the taskbar is at the top, else
    /// bottom. The default, so a new install's cards show next to the taskbar wherever it is.
    public const string TaskbarCenter = "taskbar-center";

    /// The fractions of a setting: a named spot's pair, a free place's own (kept within 0–1), else bottom right.
    /// `taskbarAtTop` is asked only for TaskbarCenter.
    public static (double X, double Y) Of(string spot, double x, double y, Func<bool> taskbarAtTop)
    {
        if (spot == TaskbarCenter) return (0.5, taskbarAtTop() ? 0 : 1);
        if (spot == "free") return (Unit(x), Unit(y));
        foreach (var s in Spots)
            if (s.Id == spot) return (s.X, s.Y);
        return (1, 1);
    }

    /// The named spot these fractions are, else `free`.
    public static string Name(double x, double y)
    {
        foreach (var s in Spots)
            if (Math.Abs(s.X - x) < 0.001 && Math.Abs(s.Y - y) < 0.001) return s.Id;
        return "free";
    }

    /// Cards in the upper half come in at the top and stack down; elsewhere they come in at the bottom and stack up.
    public static bool AtTop(double y) => y < 0.5;

    /// The window's top-left corner for these fractions.
    public static Point At(Rect work, Size window, double x, double y) =>
        new(work.Left + Edge + (Unit(x) * Room(work.Width, window.Width)), work.Top + Edge + (Unit(y) * Room(work.Height, window.Height)));

    /// The fractions of a top-left corner (inside the work area or not), rounded to four places.
    public static (double X, double Y) Fractions(Rect work, Size window, Point at) =>
        (Fraction(at.X - work.Left - Edge, Room(work.Width, window.Width)), Fraction(at.Y - work.Top - Edge, Room(work.Height, window.Height)));

    /// The corner kept inside the work area's edges.
    public static Point Clamp(Rect work, Size window, Point at) =>
        new(Math.Clamp(at.X, work.Left + Edge, work.Left + Edge + Room(work.Width, window.Width)),
            Math.Clamp(at.Y, work.Top + Edge, work.Top + Edge + Room(work.Height, window.Height)));

    /// What a line of the work area a dragged window sticks to on one axis.
    public enum Line { None, Start, Center, End }

    /// A dragged corner kept inside the work area and stuck to the nearest centre line or edge within Reach on each
    /// axis (`free`: no sticking). Against the island the edge it is at moves past it: a window held just under an island
    /// at the top sticks to the top, just over one at the bottom to the bottom, and shows clear of it again (Avoid).
    public static (Point At, Line X, Line Y) Snap(Rect work, Size window, Point at, Rect? island, bool free)
    {
        at = Clamp(work, window, at);
        if (free) return (at, Line.None, Line.None);
        double left = work.Left + Edge, right = left + Room(work.Width, window.Width), centreX = work.Left + ((work.Width - window.Width) / 2);
        double top = work.Top + Edge, bottom = top + Room(work.Height, window.Height), centreY = work.Top + ((work.Height - window.Height) / 2);
        var (x, lineX) = Nearest(at.X, (left, Line.Start), (centreX, Line.Center), (right, Line.End));
        var (y, lineY) = Nearest(at.Y, (top, Line.Start), (centreY, Line.Center), (bottom, Line.End));
        if (lineY == Line.None && island is { } i && Across(x, window.Width, i))
        {
            if (Low(work, i))
            {
                if (Math.Abs(at.Y + window.Height - (i.Top - IslandGap)) <= Reach) (y, lineY) = (bottom, Line.End);
            }
            else if (Math.Abs(at.Y - (i.Bottom + IslandGap)) <= Reach) (y, lineY) = (top, Line.Start);
        }
        return (new Point(x, y), lineX, lineY);
    }

    /// The corner moved clear of the island when the window would cover it (or come nearer than IslandGap): down under
    /// it at the top, up over it at the bottom (Pill taskbar set to the bottom), kept on the work area; elsewhere the
    /// corner as it is.
    public static Point Avoid(Rect work, Size window, Point at, Rect? island)
    {
        if (island is not { } i || !Across(at.X, window.Width, i)) return at;
        // A taskbar along a side leaves no room above or below. Stay at the chosen height.
        if (i.Height > i.Width && i.Top <= work.Top && i.Bottom >= work.Bottom)
        {
            double x = i.Left <= work.Left ? i.Right + IslandGap : i.Left - IslandGap - window.Width;
            return Clamp(work, window, new Point(x, at.Y));
        }
        if (Low(work, i))
        {
            if (at.Y + window.Height <= i.Top - IslandGap || at.Y >= i.Bottom) return at;
            double over = i.Top - IslandGap - window.Height;
            double highest = work.Top + Edge;
            return new Point(at.X, Math.Min(at.Y, Math.Max(over, highest)));
        }
        if (at.Y >= i.Bottom + IslandGap || at.Y + window.Height <= i.Top) return at;
        double under = i.Bottom + IslandGap;
        double lowest = work.Bottom - Edge - window.Height;
        return new Point(at.X, Math.Max(at.Y, Math.Min(under, lowest)));
    }

    /// The corner kept clear of every box at the screen's edges (the island, the taskbar while it shows), each as Avoid:
    /// the lowest of those at the top last and the highest of those at the bottom last, so the corner ends clear of all
    /// of those it would cover.
    public static Point AvoidAll(Rect work, Size window, Point at, IEnumerable<Rect> above)
    {
        var boxes = above.ToList();
        foreach (var box in boxes.Where(b => !Low(work, b)).OrderBy(b => b.Bottom)) at = Avoid(work, window, at, box);
        foreach (var box in boxes.Where(b => Low(work, b)).OrderByDescending(b => b.Top)) at = Avoid(work, window, at, box);
        return at;
    }

    /// A box in the lower half of the work area is at the bottom edge: the cards keep over it, not under it.
    private static bool Low(Rect work, Rect box) => box.Top + box.Bottom > work.Top + work.Bottom;

    /// The taskbar's box in DIPs while it shows at an edge of the monitor (rectangle px, at its scale): the
    /// part of its window its region leaves (`regionKind` as GetWindowRgnBox answers) on the monitor. Null when it is
    /// hidden (an empty region, or a sliver at the edge), on another monitor, or against no edge.
    /// While it slides in or out the box is the part on the screen, so a window kept clear of it follows it.
    public static Rect? Taskbar(Win32.RECT window, int regionKind, Win32.RECT regionBox, Win32.RECT monitor, double scale)
    {
        if (regionKind == 1 || scale <= 0) return null;
        int left = window.Left, top = window.Top, right = window.Right, bottom = window.Bottom;
        if (regionKind is 2 or 3)
        {
            left = window.Left + regionBox.Left;
            top = window.Top + regionBox.Top;
            right = window.Left + regionBox.Right;
            bottom = window.Top + regionBox.Bottom;
        }
        left = Math.Max(left, monitor.Left);
        top = Math.Max(top, monitor.Top);
        right = Math.Min(right, monitor.Right);
        bottom = Math.Min(bottom, monitor.Bottom);
        if (right <= left || bottom <= top) return null;
        if (window.Bottom - window.Top > window.Right - window.Left)
        {
            if ((left > monitor.Left && right < monitor.Right) || (right - left) / scale <= TaskbarSliver) return null;
        }
        else if ((top > monitor.Top && bottom < monitor.Bottom) || (bottom - top) / scale <= TaskbarSliver) return null;
        return new Rect(left / scale, top / scale, (right - left) / scale, (bottom - top) / scale);
    }

    /// The island's box in DIPs from its window: the window rectangle and the box of its region (relative to the
    /// window), `regionKind` as GetWindowRgnBox answers (0 no region: the whole window; 1 an empty one: nothing
    /// shows), on the monitor whose rectangle (px) is given at its scale. Null when nothing of it is on that monitor.
    public static Rect? Island(Win32.RECT window, int regionKind, Win32.RECT regionBox, Win32.RECT monitor, double scale)
    {
        if (regionKind == 1 || scale <= 0) return null;
        int left = window.Left, top = window.Top, right = window.Right, bottom = window.Bottom;
        if (regionKind is 2 or 3)
        {
            left = window.Left + regionBox.Left;
            top = window.Top + regionBox.Top;
            right = window.Left + regionBox.Right;
            bottom = window.Top + regionBox.Bottom;
        }
        int tallest = (int)Math.Ceiling(IslandTallest * scale);
        if (top + bottom > monitor.Top + monitor.Bottom) top = Math.Max(top, bottom - tallest); // at the bottom: its bottom band
        else bottom = Math.Min(bottom, top + tallest);
        if (right <= left || bottom <= top) return null;
        if (right <= monitor.Left || left >= monitor.Right || bottom <= monitor.Top || top >= monitor.Bottom) return null;
        return new Rect(left / scale, top / scale, (right - left) / scale, (bottom - top) / scale);
    }

    private static bool Across(double x, double width, Rect island) => x < island.Right + IslandGap && x + width > island.Left - IslandGap;

    private static (double, Line) Nearest(double v, params (double At, Line Line)[] lines)
    {
        (double at, Line line) best = (v, Line.None);
        double gap = Reach;
        foreach (var l in lines)
            if (Math.Abs(v - l.At) <= gap)
            {
                gap = Math.Abs(v - l.At);
                best = (l.At, l.Line);
            }
        return best;
    }

    private static double Room(double span, double size) => Math.Max(0, span - (2 * Edge) - size);

    private static double Fraction(double offset, double room) => room < 0.5 ? 0.5 : Math.Round(Unit(offset / room), 4);

    private static double Unit(double v) => double.IsFinite(v) ? Math.Clamp(v, 0, 1) : 0.5;
}
