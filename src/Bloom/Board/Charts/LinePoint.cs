namespace Bloom.Board.Charts;

/// One value of a line series, placed on the plot.
internal sealed record LinePoint(int Index, string Label, double Value, string ValueText, double X, double Y);
