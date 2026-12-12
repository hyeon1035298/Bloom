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

    private readonly double baseY;
    private readonly Dictionary<string, (double X, double Y, double RowH)> inFrames = new(StringComparer.Ordinal);
    private double cursorX;
    private double z;

    public BoardPlacement(BoardDoc doc)
    {
        ArgumentNullException.ThrowIfNull(doc);
        var boxes = doc.Items.Where(i => i.DeletedAt is null).Select(i => (i.X, i.Y, i.W, i.H))
            .Concat(doc.Frames.Select(f => (f.X, f.Y, f.W, f.H)))
            .Concat(doc.Stamps.Select(s => (s.X, s.Y, s.W, s.H)))
            .ToList();
        if (boxes.Count > 0)
        {
            cursorX = boxes.Max(b => b.X + b.W) + Margin;
            baseY = boxes.Min(b => b.Y);
        }
        z = doc.Items.Where(i => i.DeletedAt is null).Select(i => i.Z).DefaultIfEmpty(0).Max();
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
}
