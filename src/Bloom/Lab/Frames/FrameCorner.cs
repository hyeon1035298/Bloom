using System;
using System.Collections.Generic;
using System.Windows;

namespace Bloom.Lab;

/// One rounded corner as a run of points from the top edge down to the side edge, measured from the corner's top-left
/// extreme (x along the top edge, y down the side), in whatever unit the table it came from uses. `Square` is a single
/// point at the extreme. Measured profiles are interpolated smoothly; mirror the corner into the other three with
/// FrameOutline.RoundedRect.
internal sealed class FrameCorner
{
    /// Samples per segment of a measured profile (dense enough that the polygon reads as a curve at poster size).
    private const int SplineSteps = 14;

    /// Samples along a generated arc.
    private const int ArcSteps = 18;

    /// Exponent of the superellipse used for continuous corners (2 = circle, higher = squarer).
    private const double SquircleExponent = 4;

    /// Centripetal Catmull-Rom: no loops or overshoot where measured points are unevenly spaced.
    private const double SplineAlpha = 0.5;

    private const double Tiny = 1e-9;

    /// The profile's points, already sampled.
    public IReadOnlyList<Point> Points { get; }

    private FrameCorner(IReadOnlyList<Point> points) => Points = points;

    /// No rounding.
    public static FrameCorner Square { get; } = new([new Point(0, 0)]);

    /// A full measured profile: x,y pairs from the top edge to the side edge.
    public static FrameCorner Measured(params double[] xy) => new(Spline(Pairs(xy)));

    /// A profile measured up to the diagonal (its last pair has x = y), the rest mirrored across x = y.
    public static FrameCorner MeasuredHalf(params double[] xy)
    {
        var half = Pairs(xy);
        var all = new List<Point>(half);
        for (int i = half.Count - 2; i >= 0; i--) all.Add(new Point(half[i].Y, half[i].X));
        return new(Spline(all));
    }

    /// A circular corner of `radius`.
    public static FrameCorner Round(double radius) => radius <= 0 ? Square : new(Arc(radius, 2));

    /// A continuous (superelliptic) corner whose curve starts `tangent` from the extreme on both edges.
    public static FrameCorner Squircle(double tangent) => tangent <= 0 ? Square : new(Arc(tangent, SquircleExponent));

    private static List<Point> Pairs(double[] xy)
    {
        var list = new List<Point>(xy.Length / 2);
        for (int i = 0; i + 1 < xy.Length; i += 2) list.Add(new Point(xy[i], xy[i + 1]));
        return list;
    }

    /// Points of the superellipse quadrant from (size, 0) on the top edge to (0, size) on the side edge.
    private static List<Point> Arc(double size, double exponent)
    {
        var list = new List<Point>(ArcSteps + 1);
        double e = 2 / exponent;
        for (int i = 0; i <= ArcSteps; i++)
        {
            double a = Math.PI / 2 * (1 - (double)i / ArcSteps);
            list.Add(new Point(size * (1 - Math.Pow(Math.Cos(a), e)), size * (1 - Math.Pow(Math.Sin(a), e))));
        }
        return list;
    }

    /// The curve through every point (Barry-Goldman form of the centripetal Catmull-Rom), end tangents from a reflected neighbour.
    private static List<Point> Spline(IReadOnlyList<Point> p)
    {
        var result = new List<Point>();
        int n = p.Count;
        if (n < 3)
        {
            result.AddRange(p);
            return result;
        }
        for (int i = 0; i < n - 1; i++)
        {
            Point p0 = i > 0 ? p[i - 1] : Reflect(p[1], p[0]);
            Point p1 = p[i], p2 = p[i + 1];
            Point p3 = i + 2 < n ? p[i + 2] : Reflect(p[n - 2], p[n - 1]);
            double t0 = 0, t1 = t0 + Step(p0, p1), t2 = t1 + Step(p1, p2), t3 = t2 + Step(p2, p3);
            for (int s = 0; s < SplineSteps; s++)
            {
                double t = t1 + (t2 - t1) * s / SplineSteps;
                var a1 = Mix(p0, p1, t0, t1, t);
                var a2 = Mix(p1, p2, t1, t2, t);
                var a3 = Mix(p2, p3, t2, t3, t);
                var b1 = Mix(a1, a2, t0, t2, t);
                var b2 = Mix(a2, a3, t1, t3, t);
                result.Add(Mix(b1, b2, t1, t2, t));
            }
        }
        result.Add(p[n - 1]);
        return result;
    }

    private static Point Reflect(Point through, Point from) => new(2 * from.X - through.X, 2 * from.Y - through.Y);

    private static double Step(Point a, Point b) => Math.Max(Tiny, Math.Pow(Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y)), SplineAlpha));

    /// The point at `t` on the line between a (at ta) and b (at tb).
    private static Point Mix(Point a, Point b, double ta, double tb, double t)
    {
        double w = (t - ta) / (tb - ta);
        return new Point(a.X + (b.X - a.X) * w, a.Y + (b.Y - a.Y) * w);
    }

    /// The same corner in another unit (millimetres to points).
    public FrameCorner Scaled(double factor)
    {
        var list = new List<Point>(Points.Count);
        foreach (var p in Points) list.Add(new Point(p.X * factor, p.Y * factor));
        return new(list);
    }
}
