namespace Bloom.Board.Charts;

/// One ring of the radial chart: its band (`OuterRadius` to `InnerRadius`, centred at `Radius`), the arc of its value
/// from 12 o'clock (when `HasArc`) and the end of the 270 degree track behind it.
internal sealed record RadialRing(
    int Index, string Label, bool HasValue, double Value, string ValueText, int ColorIndex, double OuterRadius, double InnerRadius, double Radius,
    double Thickness, bool HasArc, double StartAngle, double SweepAngle, double EndAngle, double TrackSweepAngle, bool LargeArc, double StartX,
    double StartY, double EndX, double EndY, double TrackEndX, double TrackEndY);
