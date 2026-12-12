namespace Bloom.Board.Charts;

/// A tick of a vertical axis: its line at Y and its number written ending at TextX.
internal sealed record ChartYTick(double Value, string Text, double Y, double TextX, double TextY, bool IsZero);
