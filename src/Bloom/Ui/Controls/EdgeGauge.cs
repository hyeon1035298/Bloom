using System;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace Bloom.Ui;

/// The edge of a card, lit for a share of its length from its upper left corner on, the way a clock goes. `corner`: the card's.
internal sealed class EdgeGauge(Func<CornerRadius> corner) : Gauge
{
    private const double Thick = 2;

    protected override void OnRender(DrawingContext drawingContext)
    {
        if (ActualWidth <= Thick || ActualHeight <= Thick) return;
        double half = Math.Min(ActualWidth, ActualHeight) / 2;
        var line = SmoothBorder.Stroke(RenderSize, new CornerRadius(Math.Min(corner().TopLeft, half)), Thick);
        drawingContext.DrawGeometry(null, new Pen(Theme.P.Track, Thick), line);
        if (Share <= 0) return;
        var lit = new Pen(Ink, Thick);
        // one dash from where the line starts, and a gap for all the rest of it; both are counted in the pen's thickness
        if (Share < 1) (lit.DashStyle, lit.DashCap) = (new DashStyle([Share * LengthOf(line) / Thick, LengthOf(line) / Thick], 0), PenLineCap.Flat);
        drawingContext.DrawGeometry(null, lit, line);
    }

    private static double LengthOf(Geometry line)
    {
        double length = 0;
        foreach (var figure in line.GetFlattenedPathGeometry().Figures)
        {
            var at = figure.StartPoint;
            foreach (var to in figure.Segments.SelectMany(s => s switch { PolyLineSegment many => many.Points, LineSegment one => [one.Point], _ => Enumerable.Empty<Point>() }))
            {
                length += (to - at).Length;
                at = to;
            }
            length += (figure.StartPoint - at).Length;
        }
        return length;
    }
}
