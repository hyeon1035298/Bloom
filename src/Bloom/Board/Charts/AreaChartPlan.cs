using System.Collections.Generic;

namespace Bloom.Board.Charts;

/// An area chart laid out: two or more series are stacked, the axis starts at 0.
internal sealed record AreaChartPlan(
    double Width, double Height, string Variant, bool Stacked, bool ThinnedXLabels, double FillOpacity, double StrokeWidth, ChartLegend Legend,
    ChartPlot Plot, ChartScaleResult YScale, IReadOnlyList<ChartYTick> YTicks, IReadOnlyList<ChartCategoryLabel> XLabels,
    IReadOnlyList<ChartAxisLabel> AxisLabels, IReadOnlyList<AreaSeriesPlan> Series);
