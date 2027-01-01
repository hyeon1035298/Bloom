using System;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Bloom.Ui.Board;

/// The sticky note: a sheet of paper with its words from the top.
internal sealed partial class BoardCardPainter
{
    /// A note's soft shadow: its own shape drawn this far under it, the farthest the faintest.
    private static readonly (double Down, byte Dark, byte Light)[] PaperShadow = [(9, 0x18, 0x0B), (6, 0x26, 0x12), (3, 0x34, 0x18)];

    /// Laying words out is most of what a note costs, more so in two weights, so they are kept until the note's text,
    /// colour or size changes.
    private readonly ConditionalWeakTable<string, NoteWords> noteWords = new();

    private void DrawNote(in CardPaint p, Rect note, CornerRadius corners, bool raised)
    {
        var dc = p.Dc;
        var paper = BoardPaper.Of(p.Item.Sticky?.ColorSlot);
        var shape = BoardCardFace.Shape(note, corners);
        DrawPaperShadow(p, note, shape, raised);
        dc.DrawGeometry(paper.Fill, null, shape);
        DrawNoteWords(p, paper, note);
    }

    private static void DrawPaperShadow(in CardPaint p, Rect note, Geometry shape, bool raised)
    {
        var dc = p.Dc;
        foreach (var (down, dark, light) in PaperShadow)
        {
            // a little narrower the farther down, so it falls below the sheet and not beside it
            double narrower = (note.Width - down) / note.Width, reach = raised ? down * 1.6 : down;
            dc.PushTransform(new MatrixTransform(narrower, 0, 0, 1, (note.X + (note.Width / 2)) * (1 - narrower), reach));
            dc.DrawGeometry(BoardPaintKit.Fill(BoardPaintKit.Alpha(BoardPaintKit.NearBlack, p.Colors.Dark ? dark : light)), null, shape);
            dc.Pop();
        }
    }

    private void DrawNoteWords(in CardPaint p, BoardPaper paper, Rect note)
    {
        Rect room = BoardPaper.Words(note);
        string words = p.Item.Sticky?.Text ?? "";
        if (string.IsNullOrWhiteSpace(words))
        {
            p.Dc.DrawText(NoteText(Tr("내용 없음", "Empty"), p.Tone.Faint, room.Width, BoardPaper.LineHeight), room.TopLeft);
            return;
        }
        if (!noteWords.TryGetValue(words, out var set) || set.Paper != paper || set.Room != room.Size)
        {
            set = new NoteWords(paper, room.Size, SetWords(words, paper, room.Size));
            noteWords.AddOrUpdate(words, set);
        }
        p.Dc.PushTransform(new TranslateTransform(room.X, room.Y));
        p.Dc.DrawDrawing(set.Drawn);
        p.Dc.Pop();
    }

    /// The words from the top left of `room`, a head before the rest of them, frozen.
    private static DrawingGroup SetWords(string words, BoardPaper paper, Size room)
    {
        if (words.Length > MaxShownText) words = words[..MaxShownText];
        var drawn = new DrawingGroup();
        using (var dc = drawn.Open())
        {
            double y = 0;
            if (paper.Head(words, room.Width, out int rest) is { } head)
            {
                dc.DrawText(head, default);
                y = BoardPaper.LineHeight + BoardPaper.HeadGap;
                words = words[rest..];
            }
            if (room.Height - y >= BoardPaper.LineHeight) dc.DrawText(NoteText(words, paper.Ink, room.Width, room.Height - y), new Point(0, y));
        }
        drawn.Freeze();
        return drawn;
    }

    private static FormattedText NoteText(string words, Color ink, double width, double height)
    {
        const int Lines = 200;
        var text = BoardPaintKit.Text(words, BoardPaintKit.Regular, BoardPaper.WordSize, ink, width, Lines);
        text.LineHeight = BoardPaper.LineHeight;
        text.MaxTextHeight = Math.Max(BoardPaper.LineHeight, height);
        return text;
    }

    /// A note's words as they were set on this paper in a room of this size.
    private sealed record NoteWords(BoardPaper Paper, Size Room, Drawing Drawn);
}
