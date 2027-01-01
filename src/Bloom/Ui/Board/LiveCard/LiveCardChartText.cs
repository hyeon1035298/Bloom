using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace Bloom.Ui.Board;

/// The words of a chart and a table, drawn straight into a DrawingContext: measured the same way they are drawn, so the
/// layouts (which only know widths) and the drawing agree.
internal static class LiveCardChartText
{
    /// Axis numbers, legend names and value labels; the words of a table body and of a row under a pie.
    public const double Small = 11.5, Body = 12.5;

    private static readonly Typeface Face = new(Theme.Sans, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

    /// The width of `text` on one line.
    public static double Width(string text, double size, double pixelsPerDip) => Make(text, size, Brushes.Black, pixelsPerDip).Width;

    /// `text` ready to draw. `maxWidth` wraps it (or, with `oneLine`, cuts it with an ellipsis).
    public static FormattedText Make(string text, double size, Brush ink, double pixelsPerDip, double maxWidth = double.PositiveInfinity, bool oneLine = false)
    {
        var formatted = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Face, size, ink, pixelsPerDip);
        if (!double.IsInfinity(maxWidth)) formatted.MaxTextWidth = Math.Max(1, maxWidth);
        if (oneLine)
        {
            formatted.MaxLineCount = 1;
            formatted.Trimming = TextTrimming.CharacterEllipsis;
        }
        return formatted;
    }

    /// Draws `text` with its baseline at `baseline`, starting at `x` ("start"), ending there ("end") or centred on it.
    public static void Draw(DrawingContext dc, string text, double size, Brush ink, double x, double baseline, string anchor, double pixelsPerDip)
    {
        if (text.Length == 0) return;
        var formatted = Make(text, size, ink, pixelsPerDip);
        double left = anchor == "end" ? x - formatted.Width : anchor == "middle" ? x - (formatted.Width / 2) : x;
        dc.DrawText(formatted, new Point(left, baseline - formatted.Baseline));
    }
}
