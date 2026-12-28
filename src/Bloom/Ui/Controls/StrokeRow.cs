using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace Bloom.Ui;

/// Strokes and bars in a row. All that have one ink are one shape, not a call each: WPF lists every call that draws with a
/// brush of the palette and goes through the whole list for each one it adds, so a few rows drawn a stroke at a time cost
/// many times as much. It also keeps those lists short (WordInkHold).
internal static class StrokeRow
{
    public static void Draw(DrawingContext dc, Brush ink, IReadOnlyList<Rect> strokes, double round)
    {
        if (strokes.Count > 0) dc.DrawGeometry(ink, null, Shape(strokes, round));
    }

    public static Geometry Shape(IReadOnlyList<Rect> strokes, double round)
    {
        var shape = new StreamGeometry { FillRule = FillRule.Nonzero };
        using (var to = shape.Open())
            foreach (var stroke in strokes)
                Add(to, stroke, Math.Min(round, Math.Min(stroke.Width, stroke.Height) / 2));
        shape.Freeze();
        return shape;
    }

    private static void Add(StreamGeometryContext to, Rect s, double r)
    {
        var corner = new Size(r, r);
        to.BeginFigure(new Point(s.Left, s.Top + r), true, true);
        if (r == 0)
        {
            Line(s.Right, s.Top);
            Line(s.Right, s.Bottom);
            Line(s.Left, s.Bottom);
            return;
        }
        Arc(s.Left + r, s.Top);
        Line(s.Right - r, s.Top);
        Arc(s.Right, s.Top + r);
        Line(s.Right, s.Bottom - r);
        Arc(s.Right - r, s.Bottom);
        Line(s.Left + r, s.Bottom);
        Arc(s.Left, s.Bottom - r);

        void Arc(double x, double y) => to.ArcTo(new Point(x, y), corner, 0, false, SweepDirection.Clockwise, false, false);
        void Line(double x, double y) => to.LineTo(new Point(x, y), false, false);
    }
}
