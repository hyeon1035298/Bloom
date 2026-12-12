namespace Bloom.Board.Charts;

/// A series' value on one axis. `Value` is what is drawn (below 0 and missing as 0), `RawValue` what was given.
internal sealed record RadarVertex(
    int Index, string Label, bool HasValue, double RawValue, double Value, string ValueText, double Angle, double Radius, double X, double Y);
