namespace Bloom.Board.Charts;

/// An axis name: `Axis` is "y" (above the plot, left) or "x" (below it, right end); `Anchor` is "start" or "end".
internal sealed record ChartAxisLabel(string Axis, string Text, double X, double Y, string Anchor);
