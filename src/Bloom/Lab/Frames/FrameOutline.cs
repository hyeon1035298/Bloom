using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace Bloom.Lab;

/// Closed outlines as polygons, always clockwise on screen (y down): a rounded rectangle from four FrameCorners, an
/// inset copy (for the glass and screen inside a case), and the geometry a polygon draws as.
internal static class FrameOutline
{
    private const double Same = 1e-6;

    /// A rectangle whose corners follow the given profiles (units of the profiles = units of `r`).
    public static List<Point> RoundedRect(Rect r, FrameCorner topLeft, FrameCorner topRight, FrameCorner bottomRight, FrameCorner bottomLeft)
    {
        var pts = new List<Point>();
        foreach (var p in Reverse(topLeft)) Add(pts, new Point(r.Left + p.X, r.Top + p.Y));
        foreach (var p in topRight.Points) Add(pts, new Point(r.Right - p.X, r.Top + p.Y));
        foreach (var p in Reverse(bottomRight)) Add(pts, new Point(r.Right - p.X, r.Bottom - p.Y));
        foreach (var p in bottomLeft.Points) Add(pts, new Point(r.Left + p.X, r.Bottom - p.Y));
        return pts;
    }

    public static List<Point> RoundedRect(Rect r, FrameCorner all) => RoundedRect(r, all, all, all, all);

    /// Top corners rounded by `top`, bottom corners by `bottom`.
    public static List<Point> RoundedRect(Rect r, FrameCorner top, FrameCorner bottom) => RoundedRect(r, top, top, bottom, bottom);

    private static IEnumerable<Point> Reverse(FrameCorner c)
    {
        for (int i = c.Points.Count - 1; i >= 0; i--) yield return c.Points[i];
    }

    private static void Add(List<Point> pts, Point p)
    {
        if (pts.Count == 0 || Math.Abs(pts[^1].X - p.X) > Same || Math.Abs(pts[^1].Y - p.Y) > Same) pts.Add(p);
    }

    /// The outline pulled in by `d` along each vertex's normal (the bisector of its two edges, mitred). Meant for
    /// insets smaller than the corner radii, as a bezel is.
    public static List<Point> Inset(IReadOnlyList<Point> poly, double d)
    {
        int n = poly.Count;
        var result = new List<Point>(n);
        for (int i = 0; i < n; i++)
        {
            Point prev = poly[(i + n - 1) % n], cur = poly[i], next = poly[(i + 1) % n];
            var n1 = Normal(prev, cur);
            var n2 = Normal(cur, next);
            var bis = new Vector(n1.X + n2.X, n1.Y + n2.Y);
            if (bis.Length < Same) bis = n1;
            bis.Normalize();
            double scale = 1 / Math.Max(0.5, bis.X * n1.X + bis.Y * n1.Y);
            result.Add(new Point(cur.X + bis.X * d * scale, cur.Y + bis.Y * d * scale));
        }
        return result;
    }

    /// Inward unit normal of the edge a to b of a clockwise (y down) polygon.
    private static Vector Normal(Point a, Point b)
    {
        var t = b - a;
        if (t.Length < Same) return new Vector(0, 0);
        t.Normalize();
        return new Vector(-t.Y, t.X);
    }

    /// The polygon stretched so its bounds are exactly `target` (corrects the sub-percent drift of an inset).
    public static List<Point> FitTo(IReadOnlyList<Point> poly, Rect target)
    {
        Rect b = Bounds(poly);
        double sx = target.Width / b.Width, sy = target.Height / b.Height;
        var result = new List<Point>(poly.Count);
        foreach (var p in poly) result.Add(new Point(target.Left + (p.X - b.Left) * sx, target.Top + (p.Y - b.Top) * sy));
        return result;
    }

    public static Rect Bounds(IReadOnlyList<Point> poly)
    {
        double l = double.MaxValue, t = double.MaxValue, r = double.MinValue, b = double.MinValue;
        foreach (var p in poly)
        {
            l = Math.Min(l, p.X);
            t = Math.Min(t, p.Y);
            r = Math.Max(r, p.X);
            b = Math.Max(b, p.Y);
        }
        return new Rect(l, t, r - l, b - t);
    }

    /// A frozen filled geometry of the polygon.
    public static Geometry ToGeometry(IReadOnlyList<Point> poly)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(poly[0], true, true);
            var rest = new List<Point>(poly.Count - 1);
            for (int i = 1; i < poly.Count; i++) rest.Add(poly[i]);
            c.PolyLineTo(rest, true, true);
        }
        g.Freeze();
        return g;
    }

    /// The union of the parts as one frozen geometry.
    public static Geometry Union(IReadOnlyList<Geometry> parts)
    {
        Geometry all = parts[0];
        for (int i = 1; i < parts.Count; i++) all = new CombinedGeometry(GeometryCombineMode.Union, all, parts[i]);
        if (all.CanFreeze) all.Freeze();
        return all;
    }
}
