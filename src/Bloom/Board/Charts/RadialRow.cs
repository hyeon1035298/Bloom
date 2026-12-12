namespace Bloom.Board.Charts;

/// The row of one ring in the list beside or under the radial chart: swatch, name and value.
internal sealed record RadialRow(int Index, string Label, string ValueText, int ColorIndex, double X, double Y, double Width, double Height);
