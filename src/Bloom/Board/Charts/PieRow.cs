namespace Bloom.Board.Charts;

/// The row of one pie slice in the list beside or under the pie: swatch, name, value and percent.
internal sealed record PieRow(
    int Index, string Label, bool IsOther, string ValueText, string PercentText, int ColorIndex, double X, double Y, double Width, double Height);
