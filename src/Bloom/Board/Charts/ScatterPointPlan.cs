namespace Bloom.Board.Charts;

/// One dot of a scatter chart: its values and where it is on the plot. `Z` is only for the tooltip.
internal sealed record ScatterPointPlan(
    int Index, double XValue, double YValue, string XText, string YText, bool HasZ, double ZValue, string ZText, double X, double Y);
