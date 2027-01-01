using System;
using System.Windows;
using System.Windows.Controls;
using Bloom.Core;

namespace Bloom.Ui;

/// A volume or brightness control has a name, a value, a track and optional buttons.
/// `NameAt` and `FigureAt` are the middles of their lines; `Keys` is null where there is no room for them.
internal readonly record struct LevelPlaces(LevelForm Form, double Left, double Wide, double NameAt, double FigureAt, double FigureSize, Rect Line, double? Keys)
{
    /// How wide a column is and one of a low block, and the room between two of them.
    public const double Column = 62, ColumnGap = 8, LowColumn = 78, LowGap = 20;

    /// A plate of its own from this width on has the line beside the rest; the least a narrow one is.
    public const double BesideFrom = 110, PlateLeast = KeysWide + 2 * ColumnSide;

    public const double NameSize = TextSize.Aside, KeyHigh = 24;

    /// The figure in each form.
    private const double FigureColumn = 21, FigureBeside = 24, FigureLow = 20;

    /// From the top of a column, of a low block and of a plate to the middle of the name and to that of the figure.
    public const double NameIn = 9;
    private const double FigureIn = 35, FigureInLow = 32, NameOnPlate = 30, FigureOnPlate = 62;

    /// From a column's top to its line, across what takes a press on that, and what stays free before it, also in a low block.
    private const double LineFrom = 54, Pressed = 28, Before = 4, BeforeLow = 2;

    /// The keys together, the room between two and that over them.
    private const double KeysWide = 62, KeyGap = 4, KeysOver = 10;

    /// The height from which there are keys: on a wide plate, on a narrow one, and in a column of a block.
    private const double KeysBeside = 132, KeysUnder = 168;
    public const double KeysInBlock = 132;

    /// From a plate's edges: to the words, over and under the line, to the line at the right; and to a narrow one's column.
    private const double Side = HomeSpot.Side, Ends = 12, LineEnd = 13, ColumnSide = 8, ColumnOver = NameOnPlate - NameIn;

    /// How much room `lines` of them take beside each other: as columns, and in a low block where each is `column` wide.
    public static double Across(int lines) => Together(lines, Column, ColumnGap);

    public static double AcrossLow(int lines, double column) => Together(lines, column, LowGap);

    private static double Together(int lines, double each, double gap) => lines == 0 ? 0 : lines * (each + gap) - gap;

    /// On a plate of its own; `keyed`: it has keys.
    public static LevelPlaces OnPlate(Size plate, bool keyed = true) => plate.Width < BesideFrom
        ? InColumn(new Rect(ColumnSide, ColumnOver, Math.Max(0, plate.Width - 2 * ColumnSide), Math.Max(0, plate.Height - ColumnOver - Ends)), keyed && plate.Height >= KeysUnder)
        : new(LevelForm.Beside, Side, Math.Max(0, plate.Width - LineEnd - Pressed - Before - Side), NameOnPlate, FigureOnPlate, FigureBeside,
            new Rect(plate.Width - LineEnd - Pressed, Ends, Pressed, Math.Max(0, plate.Height - 2 * Ends)), plate.Height >= KeysBeside ? plate.Height - Ends - KeyHigh : null);

    /// In a column of a block, with keys under the line or not.
    public static LevelPlaces InColumn(Rect at, bool keyed) => new(LevelForm.Column, at.X, at.Width, at.Y + NameIn, at.Y + FigureIn, FigureColumn,
        new Rect(at.X + (at.Width - Pressed) / 2, at.Y + LineFrom, Pressed, Math.Max(0, at.Height - LineFrom - (keyed ? KeyHigh + KeysOver : 0))), keyed ? at.Bottom - KeyHigh : null);

    /// In a block of others, as they stand there (`form`), with the place of the keys where a column has room for it;
    /// `keyed`: one of them has some.
    public static LevelPlaces InBlock(Rect at, LevelForm form, bool keyed = true) => form == LevelForm.Low ? InLow(at) : InColumn(at, keyed && at.Height >= KeysInBlock);

    /// How far the plane of one goes past it in a block of others.
    public static Thickness Past(LevelForm form) => form == LevelForm.Low ? new(8, 6, 8, 6) : new(4, 6, 4, 6);

    /// In a block two rows high.
    private static LevelPlaces InLow(Rect at) => new(LevelForm.Low, at.X, Math.Max(0, at.Width - Pressed - BeforeLow), at.Y + NameIn, at.Y + FigureInLow, FigureLow,
        new Rect(at.Right - Pressed, at.Y, Pressed, at.Height), null);

    /// The place of key `i` of `count`.
    private Rect Key(int i, int count)
    {
        double wide = (KeysWide - KeyGap * (count - 1)) / count, from = Form == LevelForm.Column ? Left + (Wide - KeysWide) / 2 : Left;
        return new Rect(from + i * (wide + KeyGap), Keys ?? 0, wide, KeyHigh);
    }

    /// Measures the pieces for their places.
    public void Measure(UIElement name, TextBlock figure, UIElement line, params ReadOnlySpan<UIElement> keys)
    {
        figure.FontSize = figure.LineHeight = FigureSize;
        OnLine.Fit(figure, double.PositiveInfinity);
        OnLine.Fit(name, FigureEnds ? Wide - figure.DesiredSize.Width - HomeSpot.RowSide : Wide);
        line.Measure(Line.Size);
        for (int i = 0; i < keys.Length; i++)
        {
            keys[i].Visibility = Keys is null ? Visibility.Hidden : Visibility.Visible;
            keys[i].Measure(Key(i, keys.Length).Size);
        }
    }

    /// Puts the name, or what stands for it, in its place.
    public void Name(UIElement name) => On(name, NameAt);

    private void On(UIElement piece, double middle)
    {
        if (Form == LevelForm.Column) OnLine.Centre(piece, Left + Wide / 2, middle);
        else OnLine.Start(piece, Left, middle);
    }

    /// On a plate with words this wide the figure ends the name's line, as in a row, and so stands by the line it tells of.
    private const double FigureEndsFrom = 240;
    private bool FigureEnds => Form == LevelForm.Beside && Wide >= FigureEndsFrom;

    public void Arrange(UIElement name, UIElement figure, UIElement line, params ReadOnlySpan<UIElement> keys)
    {
        Name(name);
        if (FigureEnds) OnLine.End(figure, Left + Wide, NameAt);
        else On(figure, FigureAt);
        line.Arrange(Line);
        for (int i = 0; i < keys.Length; i++) keys[i].Arrange(Key(i, keys.Length));
    }
}
