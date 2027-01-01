using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Bloom.App;

namespace Bloom.Ui;

/// One thing the PC tells (PcGauge) on the home: over a ruler of how full it is, or, too low for that, all in one line.
internal sealed class PcGaugeCell : Panel
{
    private const double WordsSize = TextSize.Aside, NameSize = TextSize.Row, UnitGap = 3, SignSize = 12, RowSignSize = 16, RulerHigh = 14;

    /// From this height on its number has a line to itself, and from the second on it is a larger one.
    private const double CellFrom = 60, LargeFrom = 100;

    /// The middles of its lines, low and higher: the number, the ruler, the words, and where there is no ruler the name and
    /// the number under it.
    private const double FigureAt = 18, RulerAt = 43, WordsAt = 63, FigureAtHigh = 36, RulerAtHigh = 79, WordsAtHigh = 99;
    private const double BareNameAt = 18, BareFigureAt = 52, BareNameAtHigh = 27, BareFigureAtHigh = 70;

    private const double FigureSize = 30, FigureSizeHigh = 42, FigureSizeRow = 21;

    /// From the sign to the name, over a number and in a row; the room between two pieces.
    private const double SignWide = 18, RowSignWide = 28, Gap = 10;

    /// In a row: where the ruler starts, in shares of its width, what the number takes at its end, from what width on there
    /// is room for the ruler, and what a long name leaves of that at the least.
    private const double RulerFrom = 0.45, FigureWide = 74, RulerLeast = 240, RulerShort = 40;

    private readonly TextBlock sign = Theme.Glyph(' ', SignSize, Theme.P.TextDim), name = Theme.T("", WordsSize, Theme.P.TextDim), words = Theme.T("", WordsSize, Theme.P.TextFaint), figure;
    private readonly GaugeBar ruler = new(RulerHigh);
    private PcGauge shown;

    public PcGaugeCell(PcGauge gauge)
    {
        shown = gauge;
        figure = Figure.Of("", FigureSize, Theme.P.Text, gauge.Unit, WordsSize, UnitGap);
        foreach (var piece in (UIElement[])[sign, name, figure, ruler, words]) Children.Add(piece);
        Draw();
    }

    /// Shows the same thing as it stands now.
    public void Show(PcGauge gauge)
    {
        if (gauge == shown) return;
        shown = gauge;
        Draw();
        InvalidateMeasure();
    }

    private void Draw()
    {
        (sign.Text, name.Text, words.Text) = (shown.Sign == '\0' ? "" : shown.Sign.ToString(), shown.Name, shown.Words);
        Figure.Set(figure, shown.Number);
        ruler.Share = shown.Share ?? 0;
        AutomationProperties.SetName(ruler, $"{shown.Name} {shown.Number}{shown.Unit}");
    }

    private bool InRow(double high) => high < CellFrom;

    private static Visibility Seen(bool there) => there ? Visibility.Visible : Visibility.Hidden;

    /// In a row the room left on a drive says more than how much of it is used, which the ruler shows.
    private UIElement AtEnd => shown.Words.Length > 0 ? words : figure;

    private bool Ruled(double wide) => shown.Share is not null && wide >= RulerLeast;

    private double NameFrom => shown.Sign == '\0' ? 0 : RowSignWide;

    /// How far its name goes in a row.
    public double NameTo => NameFrom + Math.Ceiling(TextWidth.Of(shown.Name, NameSize, Theme.Regular));

    /// How far the longest name goes among the rows it stands with, whose rulers all start in one place.
    public double NamesTo
    {
        get;
        set
        {
            if (value == field) return;
            field = value;
            InvalidateMeasure();
        }
    }

    /// Where the ruler starts in a row: later than usual where a name needs that.
    private double RulerX(double wide)
    {
        double usual = RulerFrom * wide;
        return Math.Clamp(NamesTo + Gap, usual, Math.Max(usual, wide - FigureWide - RulerShort));
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var (wide, high) = (availableSize.Width, availableSize.Height);
        bool row = InRow(high), bare = shown.Share is null;
        sign.FontSize = row ? RowSignSize : SignSize;
        sign.Visibility = Seen(row || bare);
        name.FontSize = row ? NameSize : WordsSize;
        name.Foreground = row ? Theme.P.Text : Theme.P.TextDim;
        words.Foreground = row ? Theme.P.TextDim : Theme.P.TextFaint;
        figure.FontSize = figure.LineHeight = row ? FigureSizeRow : high < LargeFrom ? FigureSize : FigureSizeHigh;
        OnLine.Fit(sign, double.PositiveInfinity);
        OnLine.Fit(figure, double.PositiveInfinity);
        OnLine.Fit(words, wide);
        words.Visibility = Seen(!row || AtEnd == words);
        figure.Visibility = Seen(!row || AtEnd == figure);
        ruler.Visibility = Seen(row ? Ruled(wide) : !bare);
        ruler.Measure(new Size(row ? RulerWide(wide) : wide, RulerHigh));
        OnLine.Fit(name, row ? (Ruled(wide) ? RulerX(wide) : wide - AtEnd.DesiredSize.Width) - Gap - NameFrom : bare ? wide - SignWide : wide - figure.DesiredSize.Width - Gap);
        return new Size(wide, high);
    }

    private double RulerWide(double wide) => Math.Max(0, wide - Math.Max(FigureWide, AtEnd.DesiredSize.Width + Gap) - RulerX(wide));

    protected override Size ArrangeOverride(Size finalSize)
    {
        double wide = finalSize.Width, high = finalSize.Height;
        if (InRow(high))
        {
            double half = high / 2;
            OnLine.Start(sign, 0, half);
            OnLine.Start(name, NameFrom, half);
            OnLine.End(AtEnd, wide, half);
            ruler.Arrange(new Rect(RulerX(wide), half - RulerHigh / 2, RulerWide(wide), RulerHigh));
            (AtEnd == words ? figure : words).Arrange(default);
            return finalSize;
        }
        bool large = high >= LargeFrom;
        if (shown.Share is null)
        {
            double line = large ? BareNameAtHigh : BareNameAt;
            OnLine.Start(sign, 0, line);
            OnLine.Start(name, SignWide, line);
            OnLine.Number(figure, 0, large ? BareFigureAtHigh : BareFigureAt, figure.FontSize);
            ruler.Arrange(default);
            words.Arrange(default);
            return finalSize;
        }
        double first = large ? FigureAtHigh : FigureAt;
        OnLine.Number(figure, 0, first, figure.FontSize);
        OnLine.End(name, wide, first);
        sign.Arrange(default);
        ruler.Arrange(new Rect(0, (large ? RulerAtHigh : RulerAt) - RulerHigh / 2, wide, RulerHigh));
        OnLine.Start(words, 0, large ? WordsAtHigh : WordsAt);
        return finalSize;
    }
}
