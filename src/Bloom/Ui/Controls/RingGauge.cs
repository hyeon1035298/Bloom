using System;
using System.Windows;
using System.Windows.Media;

namespace Bloom.Ui;

/// How much is left as a ring: a flat track and over it an arc with round ends, clockwise from the top. `ink`: the arc's
/// colour, one of the palette's.
internal sealed class RingGauge : FrameworkElement
{
    private readonly Brush ink;
    private readonly double across, stroke, share;

    public RingGauge(Brush ink, double across, double stroke, double share)
    {
        (this.ink, this.across, this.stroke, this.share) = (ink, across, stroke, Math.Clamp(share, 0, 1));
        Width = Height = across;
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        double r = (across - stroke) / 2;
        var middle = new Point(across / 2, across / 2);
        drawingContext.DrawEllipse(null, Line(Theme.P.Track), middle, r, r);
        if (share <= 0) return;
        if (share >= 1) drawingContext.DrawEllipse(null, Line(ink), middle, r, r);
        else drawingContext.DrawGeometry(null, Line(ink), Arc(middle, r, share));
    }

    /// Not frozen: the palette's brushes change in place.
    private Pen Line(Brush brush) => new(brush, stroke) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };

    /// `share` of a circle, clockwise from the top: more than none, less than all.
    internal static StreamGeometry Arc(Point middle, double r, double share)
    {
        double angle = 2 * Math.PI * share;
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(middle.X, middle.Y - r), false, false);
            c.ArcTo(new Point(middle.X + r * Math.Sin(angle), middle.Y - r * Math.Cos(angle)), new Size(r, r), 0, share > 0.5, SweepDirection.Clockwise, true, false);
        }
        g.Freeze();
        return g;
    }
}
