using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace Bloom.Ui;

/// The home's large figures (what is left of a limit, a timer's time, what a period cost): tabular, in the weight the style
/// gives them, with a small faint unit or word after it on the same baseline. Its line is as tall as the size it is given,
/// so a card keeps its measures whatever the figure says.
internal static class Figure
{
    /// The one figure a card or block is about.
    public const double Large = 40;

    private static FontWeight Weight => StyleForm.Now.Words.Figure;

    /// The width of a space in Segoe UI, in its size: the room before the unit is a space of the size that gives it.
    private const double SpaceWidth = 0.274;

    /// `value` in `ink`, `unit` after it `gap` further on, faint or in an ink of its own.
    public static TextBlock Of(string value, double size, Brush ink, string? unit = null, double unitSize = 12, double gap = 2, Brush? unitInk = null)
    {
        var t = new TextBlock { FontFamily = Theme.Sans, FontSize = size, Foreground = ink, LineHeight = size, LineStackingStrategy = LineStackingStrategy.BlockLineHeight };
        Typography.SetNumeralAlignment(t, FontNumeralAlignment.Tabular);
        t.Inlines.Add(new Run(value) { FontWeight = Weight });
        if (unit is null) return t;
        t.Inlines.Add(new Run(" ") { FontSize = gap / SpaceWidth });
        t.Inlines.Add(new Run(unit) { FontSize = unitSize, Foreground = unitInk ?? Theme.P.TextFaint });
        return t;
    }

    /// How much wider than designed a character is at the most where a window puts each on whole pixels.
    private const double PixelMost = 0.5;

    /// How wide such a figure is at the most, whatever the screen's scale: its digits are all as wide as a nought.
    public static double Wide(string value, double size, string unit, double unitSize, double gap)
    {
        string even = string.Concat(value.Select(c => char.IsAsciiDigit(c) ? '0' : c));
        return TextWidth.Designed(even, size, Weight) + gap + TextWidth.Designed(unit, unitSize, Theme.Regular) + (value.Length + unit.Length) * PixelMost;
    }

    /// Another value in the same place (a time running down).
    public static void Set(TextBlock figure, string value)
    {
        if (figure.Inlines.FirstInline is Run r && r.Text != value) r.Text = value;
    }

    /// The figure made smaller where its card is too narrow for it, never cut.
    public static FrameworkElement Fitted(TextBlock figure) =>
        new Viewbox { Child = figure, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left };
}
