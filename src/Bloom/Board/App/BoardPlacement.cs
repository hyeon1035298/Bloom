using System;
using System.Collections.Generic;
using System.Linq;
using Bloom.Board.Core;

namespace Bloom.Board.App;

/// Where new cards go when the one adding them named no place: in a row to the right of everything on the board, or in
/// rows inside the frame they were put in; each on top of the others (Z).
internal sealed class BoardPlacement
{
    public const double Gap = 24;
    public const double Margin = 48;

    /// Room at a frame's top for its title.
    public const double FrameHeader = 40;

    /// A card's title strip, above its body (BoardCardPainter draws it).
    public const double CardHeader = 26;

    /// The most places FreeNear tries along each side of its area.
    private const int FreeNearSteps = 60;

    private readonly double baseY;
    private readonly Dictionary<string, (double X, double Y, double RowH)> inFrames = new(StringComparer.Ordinal);
    private double cursorX;
    private double z;

    /// `held`: spots kept for live cards that are not on the board yet (the board AI's draft cards, each
    /// BoardUiSurfaces.DefaultHeight tall). They count as taken: outside a frame like anything on the board, inside one
    /// as the frame's cells they use, in their order.
    public BoardPlacement(BoardDoc doc, IReadOnlyList<BoardUiSpot>? held = null)
    {
        ArgumentNullException.ThrowIfNull(doc);
        var boxes = Taken(doc);
        held ??= [];
        boxes.AddRange(held.Where(s => s.FrameId is null).Select(s => (s.X, s.Y, s.W, BoardUiSurfaces.DefaultHeight)));
        if (boxes.Count > 0)
        {
            cursorX = boxes.Max(b => b.X + b.W) + Margin;
            baseY = boxes.Min(b => b.Y);
        }
        z = doc.Items.Where(i => i.DeletedAt is null).Select(i => i.Z).DefaultIfEmpty(0).Max();
        foreach (var spot in held)
        {
            if (spot.FrameId is not null && doc.Frames.Find(f => f.Id == spot.FrameId) is { } frame) Next(spot.W, BoardUiSurfaces.DefaultHeight, frame);
        }
    }

    /// The top-left corner for a card of this size, and the next one moves past it.
    public (double X, double Y) Next(double w, double h, BoardFrame? frame)
    {
        if (frame is null)
        {
            var at = (cursorX, baseY);
            cursorX += w + Gap;
            return at;
        }
        if (!inFrames.TryGetValue(frame.Id, out var slot)) slot = (frame.X + Gap, frame.Y + FrameHeader, 0);
        if (slot.X > frame.X + Gap && slot.X + w > frame.X + frame.W - Gap) slot = (frame.X + Gap, slot.Y + slot.RowH + Gap, 0); // a new row
        inFrames[frame.Id] = (slot.X + w + Gap, slot.Y, Math.Max(slot.RowH, h));
        return (slot.X, slot.Y);
    }

    /// A stacking order above every card so far.
    public double NextZ() => ++z;

    /// Beside `item` (to its right), for a card that belongs with it (an AI task card next to what it reads).
    public static (double X, double Y) Beside(BoardItem item) => (item.X + item.W + Margin, item.Y);

    /// The top-left corner of a w × h box inside `area` that overlaps nothing on the board (Gap clear of it) and lies
    /// nearest the area's middle, tried every Gap out from the middle (coarser across a wide area: FreeNearSteps a side
    /// at most); null when there is no such place in it.
    public static (double X, double Y)? FreeNear(BoardDoc doc, (double X, double Y, double W, double H) area, double w, double h)
    {
        ArgumentNullException.ThrowIfNull(doc);
        var boxes = Taken(doc);
        double step = Math.Max(Gap, Math.Max(area.W, area.H) / FreeNearSteps);
        double centredX = area.X + ((area.W - w) / 2), centredY = area.Y + ((area.H - h) / 2);
        int across = (int)(area.W / 2 / step) + 1, down = (int)(area.H / 2 / step) + 1;
        (double X, double Y)? best = null;
        double bestDistance = double.MaxValue;
        for (int row = -down; row <= down; row++)
        {
            double y = centredY + (row * step);
            if (y < area.Y || y + h > area.Y + area.H) continue;
            for (int column = -across; column <= across; column++)
            {
                double x = centredX + (column * step);
                if (x < area.X || x + w > area.X + area.W) continue;
                double dx = x - centredX, dy = y - centredY, distance = (dx * dx) + (dy * dy);
                if (distance >= bestDistance) continue;
                if (boxes.Exists(b => b.X < x + w + Gap && x < b.X + b.W + Gap && b.Y < y + h + Gap && y < b.Y + b.H + Gap)) continue;
                best = (Math.Round(x), Math.Round(y));
                bestDistance = distance;
            }
        }
        return best;
    }

    /// What takes room on the board: its live cards, its frames and its stamps.
    private static List<(double X, double Y, double W, double H)> Taken(BoardDoc doc) =>
        doc.Items.Where(i => i.DeletedAt is null).Select(i => (i.X, i.Y, i.W, i.H))
            .Concat(doc.Frames.Select(f => (f.X, f.Y, f.W, f.H)))
            .Concat(doc.Stamps.Select(s => (s.X, s.Y, s.W, s.H)))
            .ToList();
}
