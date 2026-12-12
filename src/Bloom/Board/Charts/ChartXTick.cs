namespace Bloom.Board.Charts;

/// A tick of a horizontal axis: its line at X and its number written centred on TextX.
internal sealed record ChartXTick(double Value, string Text, double X, double TextX, double TextY, bool IsZero);
