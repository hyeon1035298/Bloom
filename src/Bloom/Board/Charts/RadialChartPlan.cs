using System.Collections.Generic;

namespace Bloom.Board.Charts;

/// A radial bar chart laid out: concentric rings from the outside in, in the order written.
internal sealed record RadialChartPlan(
    double Width, double Height, double Diameter, double Cx, double Cy, double OuterRadius, double InnerRadius, double Gap, double MaxValue,
    double MaxSweepAngle, string LegendPosition, IReadOnlyList<RadialRing> Rings, IReadOnlyList<RadialRow> Rows);
