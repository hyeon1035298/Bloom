using System;
using System.Windows;
using System.Windows.Media;

namespace Bloom.Ui;

/// A share round a circle, clockwise from the top, in the shape picked for every gauge (GaugeShapes): a smooth line, or a
/// ruler's strokes pointing at the middle.
internal sealed class DialGauge : Gauge
{
    /// The line: how thick at most and as a part of the radius, and the room its outer edge leaves to the box.
    private const double Thick = 5, ThickPart = 0.05, Room = 0.5;

    /// The strokes: how many on a large circle and a small one (below SmallTo across), each so manieth of them taller, how wide,
    /// and from the edge how far in the taller ones reach at most and as a part of the radius, and the others of those.
    private const int Many = 72, Few = 48, Taller = 6;
    private const double SmallTo = 130, Stroke = 2, Edge = 2, High = 12, HighPart = 0.125, Low = 2.0 / 3;

    private const double HandleSize = 6.5;

    private bool handle;

    /// Where the share ends there is something to take hold of.
    public bool Handle
    {
        set
        {
            if (value == handle) return;
            handle = value;
            InvalidateVisual();
        }
    }

    protected override double Along => Math.PI * ActualWidth;

    protected override void OnRender(DrawingContext drawingContext)
    {
        double half = Math.Min(ActualWidth, ActualHeight) / 2, thick = Math.Min(Thick, half * ThickPart), r = half - Room - thick / 2;
        if (r <= High) return;
        var middle = new Point(ActualWidth / 2, ActualHeight / 2);
        bool ruled = GaugeShapes.Now == GaugeShape.Ruler;
        if (ruled) Ruler(drawingContext, middle, half - Edge);
        else
        {
            drawingContext.DrawEllipse(null, Line(Rest, thick), middle, r, r);
            if (Share >= 1) drawingContext.DrawEllipse(null, Line(Ink, thick), middle, r, r);
            else if (Share > 0) drawingContext.DrawGeometry(null, Line(Ink, thick), RingGauge.Arc(middle, r, Share));
        }
        if (!handle) return;
        double turn = 2 * Math.PI * Share, at = ruled ? half - Edge - High / 2 : r;
        drawingContext.DrawEllipse(Ink, null, new Point(middle.X + at * Math.Sin(turn), middle.Y - at * Math.Cos(turn)), HandleSize, HandleSize);
    }

    /// Not frozen: the palette's brushes change in place.
    private static Pen Line(Brush brush, double thick) => new(brush, thick) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };

    private void Ruler(DrawingContext drawingContext, Point middle, double outer)
    {
        int all = 2 * outer < SmallTo ? Few : Many, reached = GaugeBar.Reached(Share, all);
        drawingContext.DrawGeometry(null, Line(Ink, Stroke), Rays(middle, outer, 0, reached + 1, all));
        drawingContext.DrawGeometry(null, Line(Rest, Stroke), Rays(middle, outer, reached + 1, all, all));
    }

    /// The strokes from the `from`th up to the `to`th of `all` as one shape: one call for each ink, not for each stroke (StrokeRow).
    private static StreamGeometry Rays(Point middle, double outer, int from, int to, int all)
    {
        double high = Math.Min(High, outer * HighPart);
        var rays = new StreamGeometry();
        using (var c = rays.Open())
            for (int i = from; i < Math.Min(to, all); i++)
            {
                double turn = 2 * Math.PI * i / all, inner = outer - (i % Taller == 0 ? high : high * Low);
                var way = new Vector(Math.Sin(turn), -Math.Cos(turn));
                c.BeginFigure(middle + way * (inner + Stroke / 2), false, false);
                c.LineTo(middle + way * (outer - Stroke / 2), true, false);
            }
        rays.Freeze();
        return rays;
    }
}
