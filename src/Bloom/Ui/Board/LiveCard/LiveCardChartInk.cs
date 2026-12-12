using System.Windows.Media;

namespace Bloom.Ui.Board;

/// The brushes and pens one drawing of a chart uses, taken from the theme as it is now: words in Text and TextDim,
/// the grid in Rule, the axes in Edge, marks in the series colours, and the card's own colour for the ring that sets
/// a dot apart from what it lies on.
internal sealed class LiveCardChartInk
{
    private const double LineWidth = 1;

    public LiveCardChartInk(double pixelsPerDip)
    {
        PixelsPerDip = pixelsPerDip;
        Series = LiveCardChartPalette.Brushes();
        var ground = new SolidColorBrush(BoardCanvasColors.FromTheme().CardBg);
        ground.Freeze();
        Ground = ground;
        Grid = new Pen(Theme.P.Rule, LineWidth);
        Axis = new Pen(Theme.P.Edge, LineWidth);
    }

    public double PixelsPerDip { get; }

    /// The series colours, by a mark's colour index.
    public Brush[] Series { get; }

    /// The card's colour.
    public Brush Ground { get; }

    /// Gridlines, and a chart's tracks; the lines that belong to the axes.
    public Pen Grid { get; }

    public Pen Axis { get; }

    /// Value labels and table cells.
    public Brush Text => Theme.P.Text;

    /// Axis numbers, legend names, row labels.
    public Brush Dim => Theme.P.TextDim;

    /// The faint words (a share in a row).
    public Brush Faint => Theme.P.TextFaint;

    /// A series' brush.
    public Brush Of(int colorIndex) => Series[colorIndex % Series.Length];
}
