using System.Collections.Generic;

namespace Bloom.Board.Charts;

/// A radar chart laid out. `Empty` when there are fewer than three axes: nothing is drawn but the space.
internal sealed record RadarChartPlan(
    double Width, double Height, bool Empty, double Cx, double Cy, double Radius, double MaxLabelWidth, double DotRadius, double FillOpacity,
    double StrokeWidth, ChartLegend Legend, ChartScaleResult Scale, IReadOnlyList<RadarAxis> Axes, IReadOnlyList<RadarRing> Rings,
    IReadOnlyList<RadarSeriesPlan> Series);
