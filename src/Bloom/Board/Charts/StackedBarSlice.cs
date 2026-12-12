namespace Bloom.Board.Charts;

/// One part of the single stacked bar: its share and the rectangle to fill, rounded only at the ends of the whole bar.
internal sealed record StackedBarSlice(
    int Index, string Label, double Value, string ValueText, int Percent, string PercentText, int ColorIndex, double X, double Y, double Width,
    double Height, ChartRadii Radii);
