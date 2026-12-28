using System;
using System.Windows.Media;
using Bloom.Board.Core;

namespace Bloom.Ui.Board;

/// The colours and widths a board's tools draw with, and the tints that stand for a sticky note's slot or a person in
/// the window round the board. What is drawn keeps its colour on the board whatever the theme, so these are fixed.
internal static class BoardInks
{
    /// What the pen, the highlighter and the shapes start with.
    public const string Pen = "#F5A524", Highlighter = "#17C964", Shape = "#E5484D";

    /// The strokes' colours and their names, in the order they are offered.
    public static (string Hex, string Name)[] Strokes() =>
    [
        (Pen, Tr("주황", "Orange")),
        (Shape, Tr("빨강", "Red")),
        ("#2F72D6", Tr("파랑", "Blue")),
        (Highlighter, Tr("초록", "Green")),
        ("#9B6BFF", Tr("보라", "Purple")),
        ("#7C7C88", Tr("회색", "Gray")),
    ];

    /// The strokes' widths in board units: thin, middle, thick.
    public static readonly double[] Widths = [2, 4, 8];

    private static readonly StickyColor[] People = [StickyColor.Sky, StickyColor.Amber, StickyColor.Mint, StickyColor.Rose, StickyColor.Lavender];

    /// The sticky notes' slots and their names.
    public static (StickyColor Slot, string Name)[] Stickies() =>
    [
        (StickyColor.Amber, Tr("앰버", "Amber")),
        (StickyColor.Rose, Tr("로즈", "Rose")),
        (StickyColor.Mint, Tr("민트", "Mint")),
        (StickyColor.Sky, Tr("스카이", "Sky")),
        (StickyColor.Lavender, Tr("라벤더", "Lavender")),
        (StickyColor.Neutral, Tr("뉴트럴", "Neutral")),
    ];

    /// A slot's tint on a swatch, a dot or a tile (the note itself is drawn on its BoardPaper).
    public static Color Tint(StickyColor slot) => slot switch
    {
        StickyColor.Rose => Color.FromRgb(0xE8, 0x7A, 0x96),
        StickyColor.Mint => Color.FromRgb(0x49, 0xC5, 0x96),
        StickyColor.Sky => Color.FromRgb(0x5C, 0xA4, 0xE8),
        StickyColor.Lavender => Color.FromRgb(0xA7, 0x8B, 0xFA),
        StickyColor.Neutral => Color.FromRgb(0x8E, 0x8E, 0x98),
        _ => Color.FromRgb(0xE8, 0xB9, 0x49),
    };

    /// A person's tint, the same one each time for the same name.
    public static Color PersonTint(string? name)
    {
        int sum = 0;
        foreach (char c in name ?? "") sum = unchecked((sum * 31) + c);
        return Tint(People[(sum & int.MaxValue) % People.Length]);
    }

    /// `hex` as a frozen brush; the shapes' colour when it isn't one.
    public static SolidColorBrush Brush(string hex)
    {
        var brush = new SolidColorBrush(BoardPaintKit.Parse(hex, BoardPaintKit.Parse(Shape, Colors.Red)));
        brush.Freeze();
        return brush;
    }
}
