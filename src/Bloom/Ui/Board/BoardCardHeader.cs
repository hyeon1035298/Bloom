using System;
using System.Windows;
using System.Windows.Media;
using Bloom.Board.App;
using Bloom.Board.Core;

namespace Bloom.Ui.Board;

/// The title strip at a card's top: the kind's icon and the card's name from the left, and what else it says put at the
/// right end one after another, each returning where the next one ends. The name gets what is left. Cards and the board
/// AI's draft cards are headed with it.
internal static class BoardCardHeader
{
    private const double Edge = 14, End = 10, IconSize = 13, NameSize = 13.5, NoteSize = 12, Gap = 8;
    private const double NameAt = Edge + IconSize + 9;

    /// A name with less room than this gives way: nothing more is put beside it.
    private const double LeastName = 96;

    /// The widest a tag is, unless said otherwise.
    private const double TagMost = 90;

    private static readonly Geometry Sparkle = Theme.SparkleGeometry();

    /// The ground of a tag on a card, and of a mark across the edge of one without a title strip.
    public static Color TagGround(BoardCanvasColors c)
    {
        ArgumentNullException.ThrowIfNull(c);
        return BoardPaintKit.Mix(c.CardBg, c.Text, 0.14);
    }

    /// Where the first thing at the strip's right end ends.
    public static double Start(Rect card) => card.Right - End;

    public static double Middle(Rect card) => card.Y + (BoardPlacement.CardHeader / 2);

    public static bool HasRoom(Rect card, double right) => right - card.X - NameAt > LeastName;

    public static void Icon(DrawingContext dc, Rect card, BoardItemKind kind, Color ink)
    {
        var centre = new Point(card.X + Edge + (IconSize / 2), Middle(card));
        if (kind != BoardItemKind.AiTask)
        {
            BoardPaintKit.Glyph(dc, BoardCardGlyph.Of(kind), IconSize, ink, centre);
            return;
        }
        const double Scale = 0.55, Half = 12 * Scale; // the sparkle is drawn in a box of 24
        dc.PushTransform(new MatrixTransform(Scale, 0, 0, Scale, centre.X - Half, centre.Y - Half));
        dc.DrawGeometry(BoardPaintKit.Fill(ink), null, Sparkle);
        dc.Pop();
    }

    public static double Glyph(DrawingContext dc, Rect card, double right, char glyph, Color ink)
    {
        BoardPaintKit.Glyph(dc, glyph, IconSize, ink, new Point(right - (IconSize / 2), Middle(card)));
        return right - IconSize - Gap;
    }

    /// Words on a small plate of their own.
    public static double Tag(DrawingContext dc, Rect card, double right, string words, Color ground, Color ink, double most = TagMost, char glyph = '\0', Color? dot = null)
    {
        double width = BoardPaintKit.PillWidth(words, most, glyph != '\0' || dot is not null);
        BoardPaintKit.Pill(dc, right - width, Middle(card) - (BoardPaintKit.PillHeight / 2), words, ground, ink, most, glyph, dot);
        return right - width - Gap;
    }

    /// Plain words in what a `name` leaves of the strip, and nearly half of it at least; left out where only a stub of
    /// them would fit.
    public static double Note(DrawingContext dc, Rect card, double right, string words, Color ink, string name, bool code = false)
    {
        const double Share = 0.45, LeastNote = 72;
        var face = code ? BoardPaintKit.Mono : BoardPaintKit.Regular;
        double room = right - card.X - NameAt, most = Math.Max(room * Share, room - BoardPaintKit.SizeOf(name, BoardPaintKit.Semi, NameSize).Width - Gap);
        if (most < LeastNote && BoardPaintKit.SizeOf(words, face, NoteSize).Width > most) return right;
        return right - BoardPaintKit.Words(dc, words, face, NoteSize, ink, right, Middle(card), most, toLeft: true) - Gap;
    }

    public static void Name(DrawingContext dc, Rect card, double right, string name, Color ink)
    {
        double left = card.X + NameAt;
        if (name.Length > 0 && right - left > 12) BoardPaintKit.Words(dc, name, BoardPaintKit.Semi, NameSize, ink, left, Middle(card), right - left);
    }
}
