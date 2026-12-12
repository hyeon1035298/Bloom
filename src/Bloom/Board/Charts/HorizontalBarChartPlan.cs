using System.Collections.Generic;

namespace Bloom.Board.Charts;

/// A horizontal bar chart laid out: the plot, the x axis, the category labels and the bars with their value labels.
internal sealed record HorizontalBarChartPlan(
    double Width, double Height, string Variant, double Gap, double ZeroX, bool ShowValueLabels, ChartLegend Legend, ChartPlot Plot,
    ChartScaleResult XScale, IReadOnlyList<ChartXTick> XTicks, IReadOnlyList<ChartCategoryLabel> YLabels, IReadOnlyList<ChartAxisLabel> AxisLabels,
    IReadOnlyList<BarMark> Bars, IReadOnlyList<BarValueLabel> ValueLabels);
