using System.Collections.Generic;

namespace Bloom.Board.Charts;

/// A scatter chart laid out: both axes fit the values, dots with a non-number x or y are left out.
internal sealed record ScatterChartPlan(
    double Width, double Height, double DotRadius, double DotRingWidth, int TotalPoints, ChartLegend Legend, ChartPlot Plot, ChartScaleResult XScale,
    ChartScaleResult YScale, IReadOnlyList<ChartXTick> XTicks, IReadOnlyList<ChartYTick> YTicks, IReadOnlyList<ChartAxisLabel> AxisLabels,
    IReadOnlyList<ScatterSetPlan> Datasets);
