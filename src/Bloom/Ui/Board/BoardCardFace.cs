using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Bloom.Board.App;
using Bloom.Board.Core;

namespace Bloom.Ui.Board;

/// A card's shape on the board, in board units: its box, its corners and where its body lies. The painter, the box a
/// note is written in, the live cards' cut-outs and a press on a picture's colours all ask here, so they agree.
internal static class BoardCardFace
{
    /// A card's corners, and those of a picture in a frame.
    public const double Radius = 12, PictureRadius = 8;

    /// A card is never painted smaller than this either way.
    public const double LeastSide = 40;

    /// A note's corners, and its folded one at its lower right.
    private const double PaperRadius = 4, PaperFold = 20;

    /// The card as it is painted, not turned.
    public static Rect Card(BoardItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new Rect(item.X, item.Y, Math.Max(LeastSide, item.W), Math.Max(LeastSide, item.H));
    }

    /// No title strip: a note is written on from its top, and a picture in a frame takes its whole card.
    public static bool IsBare(BoardItem item, BoardDoc doc)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(doc);
        return item.Kind == BoardItemKind.Sticky || IsFramedPicture(item, doc);
    }

    /// The card under its title strip, or all of it when it has none.
    public static Rect Body(BoardItem item, BoardDoc doc)
    {
        Rect card = Card(item);
        double strip = IsBare(item, doc) ? 0 : BoardPlacement.CardHeader;
        return new Rect(card.X, card.Y + strip, card.Width, Math.Max(0, card.Height - strip));
    }

    public static CornerRadius Corners(BoardItem item, BoardDoc doc)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (item.Kind != BoardItemKind.Sticky) return new CornerRadius(IsFramedPicture(item, doc) ? PictureRadius : Radius);
        Rect card = Card(item);
        return new CornerRadius(PaperRadius, PaperRadius, Math.Min(PaperFold, Math.Min(card.Width, card.Height) / 2), PaperRadius);
    }

    /// `box` with these corners as a frozen shape.
    public static Geometry Shape(Rect box, CornerRadius corners)
    {
        if (IsEven(corners))
        {
            var even = new RectangleGeometry(box, corners.TopLeft, corners.TopLeft);
            even.Freeze();
            return even;
        }
        var shape = new StreamGeometry();
        using (var g = shape.Open())
        {
            g.BeginFigure(new Point(box.Left + corners.TopLeft, box.Top), true, true);
            Side(g, new Point(box.Right - corners.TopRight, box.Top), new Point(box.Right, box.Top + corners.TopRight), corners.TopRight);
            Side(g, new Point(box.Right, box.Bottom - corners.BottomRight), new Point(box.Right - corners.BottomRight, box.Bottom), corners.BottomRight);
            Side(g, new Point(box.Left + corners.BottomLeft, box.Bottom), new Point(box.Left, box.Bottom - corners.BottomLeft), corners.BottomLeft);
            Side(g, new Point(box.Left, box.Top + corners.TopLeft), new Point(box.Left + corners.TopLeft, box.Top), corners.TopLeft);
        }
        shape.Freeze();
        return shape;
    }

    /// Paints `box` with these corners, `grow` out from it on every side.
    public static void Draw(DrawingContext dc, Brush? fill, Pen? line, Rect box, CornerRadius corners, double grow = 0)
    {
        ArgumentNullException.ThrowIfNull(dc);
        if (grow != 0)
        {
            box.Inflate(grow, grow);
            corners = new CornerRadius(
                Math.Max(0, corners.TopLeft + grow), Math.Max(0, corners.TopRight + grow), Math.Max(0, corners.BottomRight + grow), Math.Max(0, corners.BottomLeft + grow));
        }
        if (IsEven(corners)) dc.DrawRoundedRectangle(fill, line, box, corners.TopLeft, corners.TopLeft);
        else dc.DrawGeometry(fill, line, Shape(box, corners));
    }

    private static bool IsFramedPicture(BoardItem item, BoardDoc doc) =>
        item.Kind == BoardItemKind.Image && !string.IsNullOrEmpty(item.FrameId) && doc.Frames.Exists(f => f.Id == item.FrameId);

    private static bool IsEven(CornerRadius c) => c.TopLeft == c.TopRight && c.TopRight == c.BottomRight && c.BottomRight == c.BottomLeft;

    private static void Side(StreamGeometryContext g, Point to, Point round, double radius)
    {
        g.LineTo(to, true, false);
        g.ArcTo(round, new Size(radius, radius), 0, false, SweepDirection.Clockwise, true, false);
    }
}
