using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Bloom.Search;

namespace Bloom.Ui;

/// The measures the model picker and the folder picker share, so that their search fields, rows and headers stand on the
/// same lines whichever of them is open.
internal static class PickerSpace
{
    /// A pane's inset: above its search field or header, at its sides and under its last row.
    public const double Top = 12, Side = 10, Bottom = 10;

    /// The search field, or a header in its place, and the room under it.
    public const double Head = 32;
    public const double HeadGap = 4;

    /// A row, and the room between two.
    public const double Row = 36, RowGap = 2;

    /// A scrolling menu can show a header and eleven one-line choices before the thumb is needed.
    public const double MenuLimit = 460;

    /// From a row's plane to its words, and from what is at its end.
    public const double RowPad = 12, RowEnd = 12;

    /// The icon tile a row may begin with, and how far it is from the row's plane.
    public const double Tile = Icons.RowTile, TilePad = 10;

    /// Between what stands in a row, and from a header to its pane's sides.
    public const double CellGap = 10, HeadPad = 10;

    /// The words of a row, the faint ones beside them (what is left, a path), and the tick of the value in use.
    public const double Words = 14, Notes = TextSize.Aside, Mark = 13;

    /// The digits a row can carry: 1 to 9.
    public const int Digits = 9;

    /// A field sunk into a card: the window's own colour.
    public static Brush Field => Theme.P.Solid;

    /// How tall a pane with `rows` rows is.
    public static double Pane(int rows) => Top + Head + HeadGap + rows * (Row + RowGap) - RowGap + Bottom;

    /// A pane's list: it scrolls inside, with the thin bar menus have.
    public static ScrollViewer Scroller(UIElement content)
    {
        return new ScrollViewer
        {
            Content = content,
            Focusable = false,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Template = Launcher.ThinScroll(),
        };
    }

    /// Faint words beside a row's own (a header too).
    public static TextBlock Note(string text)
    {
        var note = Theme.T(text, Notes, Theme.P.TextFaint);
        note.VerticalAlignment = VerticalAlignment.Center;
        System.Windows.Documents.Typography.SetNumeralAlignment(note, FontNumeralAlignment.Tabular);
        return note;
    }

    /// The value in use, at the end of its row.
    public static TextBlock Tick()
    {
        var tick = Theme.Glyph(G.Check, Mark, Theme.P.Text);
        AutomationProperties.SetName(tick, Tr("지금", "Now"));
        return tick;
    }

    /// The key cap of the digit that picks the row at `index`; null past the ninth.
    public static FrameworkElement? Digit(int index)
    {
        if (index >= Digits) return null;
        var cap = Keys.Cap((index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
        cap.Margin = new Thickness(0);
        return cap;
    }
}
