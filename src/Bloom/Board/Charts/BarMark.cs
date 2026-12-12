namespace Bloom.Board.Charts;

/// One bar of a bar chart: which series and category it is, its value and the rectangle to fill, with the rounded end.
internal sealed record BarMark(
    int SeriesIndex, int CategoryIndex, string Series, string Label, double Value, string ValueText, int ColorIndex,
    double X, double Y, double Width, double Height, string RoundedEnd, ChartRadii Radii);
