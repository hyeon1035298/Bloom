using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using Bloom.Board.Core;

namespace Bloom.Ui.Board;

/// A sticky note's paper: the light tint of its slot, the same in both themes, with the dark inks that read on it (at
/// least 7:1), and how its words are set. The painter and the box a note is written in both take it from here. Every
/// tint has the amber's lightness, so notes of different slots look equally bright side by side.
internal sealed class BoardPaper
{
    /// The words' size and line, and the size of a first line that heads the rest.
    public const double WordSize = 14, HeadSize = 15, LineHeight = 21;

    /// The room between that first line and the rest.
    public const double HeadGap = 6;

    /// How far the words keep from the note's edges.
    public const double PadX = 14, PadY = 13;

    private static readonly Dictionary<StickyColor, BoardPaper> Papers = new()
    {
        [StickyColor.Amber] = new(0xE2C16E, 0xE0BD66, 0x3A2D0C, 0x2C210A),
        [StickyColor.Rose] = new(0xF7B1C0, 0xF2A9B9, 0x45232B, 0x361A21),
        [StickyColor.Mint] = new(0x94D9B8, 0x8BD3B1, 0x113727, 0x0C2B1E),
        [StickyColor.Sky] = new(0x97CFF7, 0x8EC9F3, 0x143246, 0x0E2736),
        [StickyColor.Lavender] = new(0xCDBCF8, 0xC6B5F3, 0x322946, 0x261F37),
        [StickyColor.Neutral] = new(0xC7C7CB, 0xC0C0C5, 0x2F2F31, 0x242425),
    };

    private BoardPaper(int top, int ground, int ink, int headInk)
    {
        Ground = BoardPaintKit.Rgb(ground);
        Ink = BoardPaintKit.Rgb(ink);
        HeadInk = BoardPaintKit.Rgb(headInk);
        // frozen, as the board's painters run on more than one thread
        Fill = new LinearGradientBrush(BoardPaintKit.Rgb(top), Ground, 90);
        Fill.Freeze();
    }

    /// The paper from its lighter top to its foot, and the colour of its foot.
    public Brush Fill { get; }

    public Color Ground { get; }

    public Color Ink { get; }

    public Color HeadInk { get; }

    public static BoardPaper Of(StickyColor? slot) => Papers.GetValueOrDefault(slot ?? StickyColor.Amber, Papers[StickyColor.Amber]);

    /// Where the words lie on a note this large.
    public static Rect Words(Rect note) =>
        new(note.X + PadX, note.Y + PadY, Math.Max(8, note.Width - (PadX * 2)), Math.Max(LineHeight, note.Height - (PadY * 2)));

    /// The first line of `words` when it heads the rest: it has more under it and fits one row of `width`. The rest then
    /// starts at `rest` in the words, HeadGap lower. Null otherwise.
    public FormattedText? Head(string words, double width, out int rest)
    {
        ArgumentNullException.ThrowIfNull(words);
        rest = 0;
        int cut = words.IndexOf('\n', StringComparison.Ordinal);
        if (cut <= 0 || string.IsNullOrWhiteSpace(words[..cut]) || string.IsNullOrWhiteSpace(words[(cut + 1)..])) return null;
        string line = words[..cut].TrimEnd();
        if (BoardPaintKit.SizeOf(line, BoardPaintKit.Semi, HeadSize).Width > width) return null;
        var head = BoardPaintKit.Text(line, BoardPaintKit.Semi, HeadSize, HeadInk);
        head.LineHeight = LineHeight;
        rest = cut + 1;
        return head;
    }
}
