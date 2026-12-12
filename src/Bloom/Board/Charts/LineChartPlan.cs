using System.Collections.Generic;

namespace Bloom.Board.Charts;

/// A line chart laid out. The axis fits the values; a missing value breaks the line.
internal sealed record LineChartPlan(
    double Width, double Height, string Variant, double DotRadius, double DotRingWidth, double StrokeWidth, ChartLegend Legend, ChartPlot Plot,
    ChartScaleResult YScale, IReadOnlyList<ChartYTick> YTicks, IReadOnlyList<ChartCategoryLabel> XLabels, IReadOnlyList<ChartAxisLabel> AxisLabels,
    IReadOnlyList<LineSeriesPlan> Series);
