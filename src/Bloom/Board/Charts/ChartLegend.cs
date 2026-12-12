using System.Collections.Generic;

namespace Bloom.Board.Charts;

/// The legend above a chart (shown for two series or more): its height and its wrapped entries.
internal sealed record ChartLegend(bool Show, double Height, IReadOnlyList<ChartLegendItem> Items);
