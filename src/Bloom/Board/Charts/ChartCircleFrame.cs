using System;

namespace Bloom.Board.Charts;

/// The circle and the rows of items beside or under it, which the pie and the radial chart share: a circle half the
/// width across (40 to 160), the rows to its right from a width of 300 and under it below that.
internal sealed record ChartCircleFrame(
    double Diameter, double OuterRadius, string LegendPosition, double Cx, double Cy, double Height, double RowsX, double RowsWidth, double RowsTop,
    double RowHeight, double RowPitch)
{
    private const double MinDiameter = 40, MaxDiameter = 160, SideWidth = 300, RowH = 16, RowGap = 3, SideGap = 16, BelowGap = 8;

    public static ChartCircleFrame Of(double width, int itemCount)
    {
        double diameter = Math.Min(MaxDiameter, Math.Max(MinDiameter, ChartGeometry.Round(width * 0.5)));
        double outerRadius = ChartGeometry.Clean(diameter / 2);
        double rowsHeight = itemCount > 0 ? itemCount * RowH + (itemCount - 1) * RowGap : 0;
        if (width >= SideWidth)
        {
            double height = Math.Ceiling(Math.Max(diameter, rowsHeight)), rowsX = ChartGeometry.Clean(diameter + SideGap);
            return new ChartCircleFrame(
                diameter, outerRadius, "right", outerRadius, ChartGeometry.Clean(height / 2), height, rowsX,
                ChartGeometry.Clean(Math.Max(0, width - rowsX)), ChartGeometry.Clean((height - rowsHeight) / 2), RowH, RowH + RowGap);
        }
        return new ChartCircleFrame(
            diameter, outerRadius, "bottom", ChartGeometry.Clean(width / 2), outerRadius, itemCount > 0 ? diameter + BelowGap + rowsHeight : diameter, 0, width,
            itemCount > 0 ? diameter + BelowGap : diameter, RowH, RowH + RowGap);
    }
}
