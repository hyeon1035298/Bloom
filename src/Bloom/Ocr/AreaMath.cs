using System;
using System.Collections.Generic;
using System.Windows;
using Bloom.Native;

namespace Bloom.Ocr;

/// The geometry of a picked area: from the pointer and the arrow keys, between physical pixels and an overlay's DIPs, and
/// against the monitors.
internal static class AreaMath
{
    /// The rectangle between two physical points.
    public static ScreenRect Between(Win32.POINT a, Win32.POINT b) =>
        new(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));

    /// `r` (physical, virtual-screen) in the DIPs of the overlay on `mon` at `scale`; off that monitor where `r` is.
    public static Rect ToLocal(ScreenRect r, ScreenRect mon, double scale) =>
        new((r.X - mon.X) / scale, (r.Y - mon.Y) / scale, r.Width / scale, r.Height / scale);

    /// The dimmed screen around `area` in a `room` overlay (DIPs): the bands above it, below it, left and right of it.
    /// Together they cover the room but for the part of the area inside it, and none lies over another. With no area
    /// (empty, or all of it off the room) the bands that are left cover the whole room.
    public static (Rect above, Rect below, Rect left, Rect right) DimBands(Size room, Rect area)
    {
        if (area.IsEmpty) return (new Rect(room), default, default, default);
        double left = Math.Clamp(area.Left, 0, room.Width), right = Math.Clamp(area.Right, left, room.Width);
        double top = Math.Clamp(area.Top, 0, room.Height), bottom = Math.Clamp(area.Bottom, top, room.Height);
        return (new Rect(0, 0, room.Width, top), new Rect(0, bottom, room.Width, room.Height - bottom),
            new Rect(0, top, left, bottom - top), new Rect(right, top, room.Width - right, bottom - top));
    }

    /// How near a monitor an area counts as on it (physical pixels): one that ends at the monitor's edge, or has no
    /// height yet, is still drawn there.
    private const int FrameReach = 4;

    /// Whether `area` shows on `mon`: it overlaps it, or comes within `FrameReach` of it.
    public static bool Reaches(ScreenRect area, ScreenRect mon) =>
        area.X - FrameReach < mon.Right && area.Right + FrameReach > mon.X && area.Y - FrameReach < mon.Bottom && area.Bottom + FrameReach > mon.Y;

    /// The smallest rectangle around all of `boxes`.
    public static ScreenRect Around(IReadOnlyList<ScreenRect> boxes)
    {
        if (boxes.Count == 0) return default;
        int x = int.MaxValue, y = int.MaxValue, right = int.MinValue, bottom = int.MinValue;
        foreach (var b in boxes)
        {
            (x, y) = (Math.Min(x, b.X), Math.Min(y, b.Y));
            (right, bottom) = (Math.Max(right, b.Right), Math.Max(bottom, b.Bottom));
        }
        return new ScreenRect(x, y, right - x, bottom - y);
    }

    /// What `a` and `b` share; default when nothing.
    public static ScreenRect Shared(ScreenRect a, ScreenRect b)
    {
        int x = Math.Max(a.X, b.X), y = Math.Max(a.Y, b.Y), right = Math.Min(a.Right, b.Right), bottom = Math.Min(a.Bottom, b.Bottom);
        return right > x && bottom > y ? new ScreenRect(x, y, right - x, bottom - y) : default;
    }

    private static long Pixels(ScreenRect r) => (long)r.Width * r.Height;

    /// How many of the area's pixels the screens hold.
    private static long Seen(ScreenRect area, IReadOnlyList<ScreenRect> monitors)
    {
        long seen = 0;
        foreach (var m in monitors) seen += Pixels(Shared(area, m));
        return seen;
    }

    /// Whether every pixel of `area` is on a screen.
    public static bool Whole(ScreenRect area, IReadOnlyList<ScreenRect> monitors) => Seen(area, monitors) == Pixels(area);

    /// The monitor that holds the most of `area`, the first when none holds any.
    public static ScreenRect MostOn(ScreenRect area, IReadOnlyList<ScreenRect> monitors)
    {
        var most = monitors[0];
        foreach (var m in monitors)
            if (Pixels(Shared(area, m)) > Pixels(Shared(area, most))) most = m;
        return most;
    }

    /// `area` moved by (dx, dy), an arrow key's step; as it is when less of it would be on the screens.
    public static ScreenRect Step(ScreenRect area, int dx, int dy, IReadOnlyList<ScreenRect> monitors)
    {
        var moved = area with { X = area.X + dx, Y = area.Y + dy };
        return Seen(moved, monitors) < Seen(area, monitors) ? area : moved;
    }

    /// `area` with the sides `grip` holds moved as the pointer went from `from` to `to`. Past the opposite side it turns
    /// over; it never gets smaller than an area can be, nor leaves `screens` (the rectangle around the monitors).
    public static ScreenRect Pull(ScreenRect area, AreaGrip grip, Win32.POINT from, Win32.POINT to, ScreenRect screens)
    {
        var (x, width) = Pull(area.X, area.Right, grip.HasFlag(AreaGrip.Left), grip.HasFlag(AreaGrip.Right), from.X, to.X, screens.X, screens.Right);
        var (y, height) = Pull(area.Y, area.Bottom, grip.HasFlag(AreaGrip.Top), grip.HasFlag(AreaGrip.Bottom), from.Y, to.Y, screens.Y, screens.Bottom);
        return new ScreenRect(x, y, width, height);
    }

    private static (int start, int length) Pull(int start, int end, bool first, bool last, int from, int to, int low, int high)
    {
        if ((!first && !last) || from == to) return (start, end - start);
        int still = first ? end : start;
        // the pointer stops on the screens' last pixel: there the side goes all the way, however far from it it was taken
        int moved = to <= low ? low : to >= high - 1 ? high : Math.Clamp((first ? start : end) + to - from, low, high);
        if (Math.Abs(moved - still) < ScreenRect.Least)
        {
            bool before = moved == still ? first : moved < still;
            moved = before ? still - ScreenRect.Least : still + ScreenRect.Least;
            if (moved < low) moved = still + ScreenRect.Least;
            else if (moved > high) moved = still - ScreenRect.Least;
        }
        return (Math.Min(moved, still), Math.Abs(moved - still));
    }

    /// The sides `grip` holds now that `held` was pulled into `now`: the opposite ones once it turned over.
    public static AreaGrip Turned(AreaGrip grip, ScreenRect held, ScreenRect now)
    {
        const AreaGrip across = AreaGrip.Left | AreaGrip.Right, down = AreaGrip.Top | AreaGrip.Bottom;
        if ((grip.HasFlag(AreaGrip.Left) && now.X >= held.Right) || (grip.HasFlag(AreaGrip.Right) && now.Right <= held.X)) grip ^= across;
        if ((grip.HasFlag(AreaGrip.Top) && now.Y >= held.Bottom) || (grip.HasFlag(AreaGrip.Bottom) && now.Bottom <= held.Y)) grip ^= down;
        return grip;
    }

    // the band an edge is taken by (DIPs): mostly outside the frame, so a pen stroke that begins near the edge still draws.
    // A corner is taken from a little farther out, and by the last stretch of both its edges
    private const double GripOut = 8, GripIn = 3, CornerOut = 11, CornerAlong = 14;

    /// The sides of `area` (DIPs) a press at `at` takes hold of.
    public static AreaGrip GripAt(Rect area, Point at)
    {
        if (area.IsEmpty) return AreaGrip.None;
        var corner = Ends(area, at, CornerAlong);
        bool atCorner = (corner & (AreaGrip.Left | AreaGrip.Right)) != 0 && (corner & (AreaGrip.Top | AreaGrip.Bottom)) != 0;
        if (!Rect.Inflate(area, atCorner ? CornerOut : GripOut, atCorner ? CornerOut : GripOut).Contains(at)) return AreaGrip.None;
        var edge = Ends(area, at, GripIn);
        return edge != AreaGrip.None && atCorner ? corner : edge;
    }

    /// The sides `at` is past, or no more than `inside` from; between two sides near each other, the nearer one.
    private static AreaGrip Ends(Rect area, Point at, double inside)
    {
        double across = Math.Min(inside, area.Width / 2), down = Math.Min(inside, area.Height / 2);
        return (at.X <= area.Left + across ? AreaGrip.Left : at.X >= area.Right - across ? AreaGrip.Right : AreaGrip.None)
            | (at.Y <= area.Top + down ? AreaGrip.Top : at.Y >= area.Bottom - down ? AreaGrip.Bottom : AreaGrip.None);
    }
}
