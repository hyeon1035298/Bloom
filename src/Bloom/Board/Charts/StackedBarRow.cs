namespace Bloom.Board.Charts;

/// The row of one part under the single stacked bar: swatch, name, value and percent.
internal sealed record StackedBarRow(
    int Index, string Label, string ValueText, string PercentText, int ColorIndex, double X, double Y, double Width, double Height);
