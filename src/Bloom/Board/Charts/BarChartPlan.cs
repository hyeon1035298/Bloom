using System.Collections.Generic;

namespace Bloom.Board.Charts;

/// A vertical bar chart laid out: the plot, the y axis, the category labels and the bars with their value labels.
internal sealed record BarChartPlan(
    double Width, double Height, string Variant, double Gap, double ZeroY, bool ShowValueLabels, ChartLegend Legend, ChartPlot Plot,
    ChartScaleResult YScale, IReadOnlyList<ChartYTick> YTicks, IReadOnlyList<ChartCategoryLabel> XLabels, IReadOnlyList<ChartAxisLabel> AxisLabels,
    IReadOnlyList<BarMark> Bars, IReadOnlyList<BarValueLabel> ValueLabels);
