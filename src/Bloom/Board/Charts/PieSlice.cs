namespace Bloom.Board.Charts;

/// One slice of a pie: its share and angles, and the points of its outer and inner arc. `IsOther` marks the slice that
/// folds the sixth and later values (its Label is "other"; the renderer words it).
internal sealed record PieSlice(
    int Index, string Label, bool IsOther, int FoldedCount, double Value, string ValueText, int Percent, string PercentText, int ColorIndex,
    double StartAngle, double SweepAngle, double EndAngle, bool LargeArc, double StartX, double StartY, double EndX, double EndY,
    double InnerStartX, double InnerStartY, double InnerEndX, double InnerEndY);
