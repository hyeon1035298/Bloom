using System.Collections.Generic;

namespace Bloom.Board.Charts;

/// A pie or donut chart laid out.
internal sealed record PieChartPlan(
    double Width, double Height, string Variant, double Diameter, double Cx, double Cy, double OuterRadius, double InnerRadius, double SliceGap,
    double Total, string LegendPosition, IReadOnlyList<PieSlice> Slices, IReadOnlyList<PieRow> Rows);
