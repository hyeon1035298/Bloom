namespace Bloom.Board.Charts;

/// One axis of the radar: its tip at (X, Y), its label (cut with an ellipsis when too long) and where the label is written.
internal sealed record RadarAxis(
    int Index, string RawLabel, string Label, bool Truncated, int LabelLength, double Angle, double X, double Y, double LabelX, double LabelY, string Anchor);
