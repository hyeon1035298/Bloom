using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Controls;
using Bloom.Core;
using Bloom.Native;

namespace Bloom.Ui;

/// A snap leaves one gap between opposite edges that share a stretch, not just a corner.
/// Each saved offset includes its gaps and stands on its own, even after a neighbour closes.
internal static class ToolJoin
{
    private const int Gap = 8;
    public static int Spacing(double scale) => (int)Math.Round(Gap * scale);

    public static bool Joined(Win32.RECT tool, Win32.RECT other, int gap) => Edge(tool, other, gap) is not null;

    private static Dock? Edge(Win32.RECT tool, Win32.RECT other, int gap, int tolerance = 0, bool legacy = false)
    {
        bool Fits(long distance)
        {
            if (Math.Abs(distance - gap) <= tolerance) return true;
            if (!legacy) return false;
            if (distance == 0) return true;
            // The old offset includes a screen gap but not the zoom used to save it.
            foreach (double scale in Theme.Scales)
                if (Math.Abs(distance - Spacing(1 / scale)) <= tolerance) return true;
            return false;
        }
        if (tool.Top < other.Bottom && tool.Bottom > other.Top)
        {
            if (Fits((long)tool.Left - other.Right)) return Dock.Left;
            if (Fits((long)other.Left - tool.Right)) return Dock.Right;
        }
        if (tool.Left < other.Right && tool.Right > other.Left)
        {
            if (Fits((long)tool.Top - other.Bottom)) return Dock.Top;
            if (Fits((long)other.Top - tool.Bottom)) return Dock.Bottom;
        }
        return null;
    }

    private static string Follow(Dock side) => side switch { Dock.Left => "right", Dock.Top => "bottom", _ => "none" };
    private static int Priority(string? hang) => hang switch { "right" => 3, "none" => 2, "bottom" => 1, _ => 0 };

    // A clipped launcher doesn't change its saved size. Measuring from this origin in both
    // directions lets only the tools following the clipped edge move in with it.
    private static (int x, int y) Origin(string? hang, Win32.RECT home, (int w, int h) size, double k) =>
        (hang == "right" ? home.Right - (int)Math.Round(size.w * k) : home.Left,
         hang == "bottom" ? home.Bottom - (int)Math.Round(size.h * k) : home.Top);

    public static ToolPlace Pin(Win32.RECT box, Win32.RECT home, (int w, int h) size, double k,
        IEnumerable<(ToolPlace place, Win32.RECT shown, Win32.RECT intended)> neighbours, string? fallback = null)
    {
        int gap = Spacing(k);
        var direct = Edge(box, home, gap);
        var links = neighbours.Select(n => (n.place, n.intended, side: Edge(box, n.shown, gap)))
            .Where(n => n.side is not null).ToList();
        string hang = direct is { } side ? Follow(side)
            : links.Select(n => n.place).MaxBy(p => Priority(p.Hang))?.Hang ?? fallback ?? "none";
        var origin = Origin(hang, home, size, k);
        int X(int edge) => (int)Math.Round((edge - origin.x) / k);
        int Y(int edge) => (int)Math.Round((edge - origin.y) / k);
        int left = X(box.Left), right = X(box.Right), top = Y(box.Top), bottom = Y(box.Bottom);
        // Prefer the exact stored edge to a round trip through pixels, but only if that
        // edge was shown in the same frame of reference, without a monitor adjustment.
        foreach (var (other, intended, join) in links)
        {
            var at = Origin(other.Hang, home, size, k);
            if (join == Dock.Left && at.x == origin.x && box.Left == intended.Right + gap) left = other.X + other.W + Gap;
            if (join == Dock.Right && at.x == origin.x && box.Right == intended.Left - gap) right = other.X - Gap;
            if (join == Dock.Top && at.y == origin.y && box.Top == intended.Bottom + gap) top = other.Y + other.H + Gap;
            if (join == Dock.Bottom && at.y == origin.y && box.Bottom == intended.Top - gap) bottom = other.Y - Gap;
        }
        if (direct == Dock.Left) left = size.w + Gap;
        if (direct == Dock.Right) right = -Gap;
        if (direct == Dock.Top) top = size.h + Gap;
        if (direct == Dock.Bottom) bottom = -Gap;
        return new ToolPlace { Hang = hang, X = left, Y = top, W = right - left, H = bottom - top };
    }

    public static Win32.RECT Project(ToolPlace spot, Win32.RECT home, (int w, int h) size, double k)
    {
        var (x, y) = Origin(spot.Hang, home, size, k);
        return new Win32.RECT
        {
            Left = x + (int)Math.Round(spot.X * k),
            Right = x + (int)Math.Round((spot.X + spot.W) * k),
            Top = y + (int)Math.Round(spot.Y * k),
            Bottom = y + (int)Math.Round((spot.Y + spot.H) * k),
        };
    }

    /// Rounding two ends separately can put a joint a pixel off. Adjust just one
    /// facing edge, not the far end that the next window measures from.
    public static Win32.RECT Align(Win32.RECT box, Win32.RECT home, List<Win32.RECT> boxes, int gap)
    {
        var result = box;
        foreach (var other in boxes)
        {
            switch (Edge(box, other, gap, tolerance: 1))
            {
                case Dock.Left: result.Left = other.Right + gap; break;
                case Dock.Top: result.Top = other.Bottom + gap; break;
            }
        }
        switch (Edge(box, home, gap, tolerance: 1))
        {
            case Dock.Left: result.Left = home.Right + gap; break;
            case Dock.Right: result.Right = home.Left - gap; break;
            case Dock.Top: result.Top = home.Bottom + gap; break;
            case Dock.Bottom: result.Bottom = home.Top - gap; break;
        }
        return result;
    }

    /// Older offsets were either flush or included a screen gap. Walk the original
    /// links once on restore; a known hanging edge marks an already converted offset.
    public static bool Restore(List<ToolPlace> places, int width, int height, double zoom, (int w, int h)? shown = null)
    {
        var free = places.FindAll(p => p is { Edge: "free", W: > 0, H: > 0 });
        var waiting = free.Where(p => p.Hang is null).OrderBy(p => Math.Abs((long)p.X) + Math.Abs((long)p.Y)).ToList();
        if (waiting.Count == 0) return false;
        var home = new ToolPlace { W = width, H = height };
        var visible = new Win32.RECT { Right = Math.Min(width, shown?.w ?? width), Bottom = Math.Min(height, shown?.h ?? height) };
        var original = free.Append(home).ToDictionary(p => p, p =>
            new Win32.RECT { Left = p.X, Top = p.Y, Right = p.X + p.W, Bottom = p.Y + p.H });
        var placed = free.Where(p => p.Hang is not null).Prepend(home).ToList();
        int gap = Spacing(1 / zoom);
        while (waiting.Count > 0)
        {
            // Direct links first, then each successive row. A loose group keeps its nearest member in place.
            Dock? Join(ToolPlace p, ToolPlace other) => Edge(original[p], original[other], gap, tolerance: 1, legacy: true)
                ?? (other == home ? Edge(original[p], visible, gap, tolerance: 1, legacy: true) : null);
            var next = waiting.Where(p => placed.Exists(other => Join(p, other) is not null)).ToList();
            if (next.Count == 0) next.Add(waiting[0]);
            foreach (var p in next)
            {
                var links = placed.Select(other => (other, side: Join(p, other))).Where(n => n.side is not null)
                    .OrderByDescending(n => n.other == home ? 4 : Priority(n.other.Hang)).ToList();
                if (links.Count == 0)
                    p.Hang = p.X >= width ? "right" : p.Y >= height ? "bottom" : "none";
                else
                {
                    var (anchor, side) = links[0];
                    p.Hang = anchor == home ? Follow(side!.Value) : anchor.Hang;
                    p.X += anchor.X - original[anchor].Left;
                    p.Y += anchor.Y - original[anchor].Top;
                    // A second neighbour can set the other axis of a row or column.
                    foreach (var (other, join) in links.AsEnumerable().Reverse())
                    {
                        if (join == Dock.Left) p.X = other.X + other.W + Gap;
                        if (join == Dock.Right) p.X = other.X - Gap - p.W;
                        if (join == Dock.Top) p.Y = other.Y + other.H + Gap;
                        if (join == Dock.Bottom) p.Y = other.Y - Gap - p.H;
                    }
                }
                placed.Add(p);
                waiting.Remove(p);
            }
        }
        return true;
    }
}
