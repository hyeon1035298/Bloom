using System;

namespace Bloom.Board.Charts;

/// The numbers and shapes every chart layout shares. Angles are degrees clockwise from 12 o'clock. The operations
/// run in the order the web viewer's 63-livecard-charts.js runs them, so both give the same doubles.
internal static class ChartGeometry
{
    /// Series colours come from a ring of this many; a seventh series wraps to the first.
    public const int ColorRing = 6;

    /// The rounded end of a bar, and the gap between marks that touch.
    public const double BarRadius = 4, MarkGap = 2;

    private const double DegreesToRadians = Math.PI / 180;

    /// Where a coordinate system's `-0` becomes `0` (a result never holds a negative zero).
    public static double Clean(double n) => n == 0 ? 0 : n;

    public static double Clamp(double value, double low, double high) => value < low ? low : value > high ? high : value;

    /// A width that can be laid out in: finite and above 0, else 1.
    public static double SafeWidth(double width) => double.IsFinite(width) && width > 0 ? Clean(width) : 1;

    /// Rounds halves up (toward positive infinity), as JavaScript's Math.round does.
    public static double Round(double value)
    {
        double floor = Math.Floor(value);
        return value - floor >= 0.5 ? floor + 1 : floor;
    }

    /// Share of a whole as a whole number of percent, halves up.
    public static int PercentOf(double share) => (int)Math.Floor(share * 100 + 0.5 + 1e-9);

    /// Cosine and sine of the angle in the chart's convention; the four cardinal angles are exact.
    public static (double Cos, double Sin) UnitTrig(double angle)
    {
        double norm = (angle % 360 + 360) % 360;
        if (norm == 0) return (0, -1);
        if (norm == 90) return (1, 0);
        if (norm == 180) return (0, 1);
        if (norm == 270) return (-1, 0);
        double rad = (angle - 90) * DegreesToRadians;
        return (Math.Cos(rad), Math.Sin(rad));
    }

    /// The point `radius` from the centre at `angle`.
    public static ChartPoint Polar(double cx, double cy, double radius, double angle)
    {
        var (cos, sin) = UnitTrig(angle);
        return new ChartPoint(Clean(cx + radius * cos), Clean(cy + radius * sin));
    }

    /// The corner radii of a bar whose value end is `roundedEnd` ("top", "bottom", "right", "left", else none).
    public static ChartRadii Radii(string roundedEnd, double width, double height)
    {
        switch (roundedEnd)
        {
            case ChartEnds.Top:
                {
                    double r = Clean(Math.Min(Math.Min(BarRadius, width / 2), height));
                    return new ChartRadii(r, r, 0, 0);
                }
            case ChartEnds.Bottom:
                {
                    double r = Clean(Math.Min(Math.Min(BarRadius, width / 2), height));
                    return new ChartRadii(0, 0, r, r);
                }
            case ChartEnds.Right:
                {
                    double r = Clean(Math.Min(Math.Min(BarRadius, width), height / 2));
                    return new ChartRadii(0, r, r, 0);
                }
            case ChartEnds.Left:
                {
                    double r = Clean(Math.Min(Math.Min(BarRadius, width), height / 2));
                    return new ChartRadii(r, 0, 0, r);
                }
            default:
                return new ChartRadii(0, 0, 0, 0);
        }
    }
}
