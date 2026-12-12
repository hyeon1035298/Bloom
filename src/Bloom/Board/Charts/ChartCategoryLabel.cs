namespace Bloom.Board.Charts;

/// The name of one category written on an axis (below a column, left of a row, under a point of a line).
internal sealed record ChartCategoryLabel(int Index, string Text, double X, double Y, string Anchor);
