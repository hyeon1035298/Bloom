namespace Bloom.Board.Charts;

/// The value written at the end of a bar (`BarIndex` is the bar's place in the plan's Bars).
internal sealed record BarValueLabel(int BarIndex, string Text, double X, double Y, string Anchor);
