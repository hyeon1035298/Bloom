using System;
using System.Windows;
using System.Windows.Media;

namespace Bloom.Ui;

/// What is left of a timer as a small dial before its name: a faint ring, the part still left of it over that, and the same
/// part filled inside.
internal sealed class TimerDial : Gauge
{
    /// The dial's box, and from its middle to the middle of the ring's line and to the edge of the filled part.
    public const double Across = 14;
    private const double Ring = 6.2, Inner = 4.2;

    /// The ring's line, the line of the part left, and how strong the ring is beside it.
    private const double Thin = 1.3, Thick = 1.5, Faint = 0.43;

    public TimerDial() => Width = Height = Across;

    protected override double Along => 2 * Math.PI * Ring;

    protected override void OnRender(DrawingContext drawingContext)
    {
        var middle = new Point(Across / 2, Across / 2);
        drawingContext.PushOpacity(Theme.P.ContrastTheme ? 1 : Faint);
        drawingContext.DrawEllipse(null, new Pen(Ink, Thin), middle, Ring, Ring);
        drawingContext.Pop();
        if (Share <= 0) return;
        if (Share >= 1)
        {
            drawingContext.DrawEllipse(null, new Pen(Ink, Thick), middle, Ring, Ring);
            drawingContext.DrawEllipse(Ink, null, middle, Inner, Inner);
            return;
        }
        // not frozen: the palette's brushes change in place
        drawingContext.DrawGeometry(null, new Pen(Ink, Thick) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, RingGauge.Arc(middle, Ring, Share));
        drawingContext.DrawGeometry(Ink, null, Slice(middle, Inner, Share));
    }

    /// `share` of a disc, clockwise from the top: more than none, less than all.
    private static StreamGeometry Slice(Point middle, double r, double share)
    {
        double angle = 2 * Math.PI * share;
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(middle, true, true);
            c.LineTo(new Point(middle.X, middle.Y - r), true, false);
            c.ArcTo(new Point(middle.X + r * Math.Sin(angle), middle.Y - r * Math.Cos(angle)), new Size(r, r), 0, share > 0.5, SweepDirection.Clockwise, true, false);
        }
        g.Freeze();
        return g;
    }
}
