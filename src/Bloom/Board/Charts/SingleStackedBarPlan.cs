using System.Collections.Generic;

namespace Bloom.Board.Charts;

/// A single stacked bar laid out: one 12 tall bar split into parts, and a row per part under it.
internal sealed record SingleStackedBarPlan(
    double Width, double Height, double BarHeight, double Gap, double Total, IReadOnlyList<StackedBarSlice> Slices, IReadOnlyList<StackedBarRow> Rows);
