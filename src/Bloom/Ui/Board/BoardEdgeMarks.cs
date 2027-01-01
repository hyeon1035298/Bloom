using System;
using System.Windows;
using System.Windows.Media;
using Bloom.Board.Core;
using Bloom.Search;

namespace Bloom.Ui.Board;

/// The marks of a card without a title strip (a note, a picture in a frame): a pin when it is pinned and the place it
/// came from when it has one, across its top edge at the left, clear of its words.
internal static class BoardEdgeMarks
{
    private const double Inset = 12, Gap = 4, PinWidth = 22, LinkMost = 128;

    /// How far the marks' middle stands above the card's top edge.
    private const double Rise = 6;

    /// Where the marks of `item` lie in board units before it is turned; null when it has none.
    public static Rect? Bounds(BoardItem item, BoardDoc doc)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (!BoardCardFace.IsBare(item, doc)) return null;
        string? host = BoardSourceHost.Of(doc, item.Id);
        if (!item.Locked && host is null) return null;
        double width = host is null ? PinWidth : LinkAt(item) + BoardPaintKit.PillWidth(host, Most(item), true);
        return new Rect(At(item), new Size(width, BoardPaintKit.PillHeight));
    }

    public static void Draw(DrawingContext dc, BoardItem item, BoardDoc doc, BoardCanvasColors colors)
    {
        ArgumentNullException.ThrowIfNull(dc);
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(colors);
        Point at = At(item);
        Color ground = BoardCardHeader.TagGround(colors);
        if (item.Locked)
        {
            var plate = new Rect(at, new Size(PinWidth, BoardPaintKit.PillHeight));
            dc.DrawRoundedRectangle(BoardPaintKit.Fill(ground), null, plate, BoardPaintKit.PillRadius, BoardPaintKit.PillRadius);
            BoardPaintKit.Glyph(dc, G.Pin, 12, colors.Text, new Point(at.X + (PinWidth / 2), at.Y + (BoardPaintKit.PillHeight / 2)));
        }
        if (BoardSourceHost.Of(doc, item.Id) is { } host)
            BoardPaintKit.Pill(dc, at.X + LinkAt(item), at.Y, host, ground, colors.Text, Most(item), G.Link);
    }

    private static Point At(BoardItem item) => new(item.X + Inset, item.Y - Rise - (BoardPaintKit.PillHeight / 2));

    /// The link's place, after the pin when there is one.
    private static double LinkAt(BoardItem item) => item.Locked ? PinWidth + Gap : 0;

    private static double Most(BoardItem item) => Math.Min(LinkMost, BoardCardFace.Card(item).Width - (Inset * 2) - LinkAt(item));
}
