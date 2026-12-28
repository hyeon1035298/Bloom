using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace Bloom.Ui;

/// How wide a line of the interface's font is as the windows draw it (whole pixels, their Display mode), without laying
/// out a text block: for what must know its room before it is shown, or keep it while its weight changes.
internal static class TextWidth
{
    public static double Of(string line, double size, FontWeight weight) => Of(line, size, new Typeface(Theme.Sans, FontStyles.Normal, weight, FontStretches.Normal));

    /// The same in another typeface than the interface's.
    public static double Of(string line, double size, Typeface face) => Of(line, size, face, TextFormattingMode.Display);

    /// How wide it is by the font alone, before the pixels of any window.
    public static double Designed(string line, double size, FontWeight weight) =>
        Of(line, size, new Typeface(Theme.Sans, FontStyles.Normal, weight, FontStretches.Normal), TextFormattingMode.Ideal);

    private static double Of(string line, double size, Typeface face, TextFormattingMode mode) =>
        new FormattedText(line, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, face, size, Brushes.Black, null, mode, 1).WidthIncludingTrailingWhitespace;
}
