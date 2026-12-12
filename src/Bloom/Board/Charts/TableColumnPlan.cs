namespace Bloom.Board.Charts;

/// One column of a table: its header, kind ("string", "number" or "action"), alignment, the width its content wants and
/// the room it gets.
internal sealed record TableColumnPlan(int Index, string Label, string Type, string Align, int NaturalWidth, double X, double Width);
