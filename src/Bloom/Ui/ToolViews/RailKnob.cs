using System;
using System.Windows;
using System.Windows.Media;

namespace Bloom.Ui;

/// The pale handle on a thin rail (LevelRail, SeekBar), a little larger under the pointer and while it is held. It grows
/// from the size last seen, so that a quick pass over it never jumps.
internal sealed class RailKnob(FrameworkElement owner)
{
    private readonly MotionTrack track = new();
    private double size = 1, target = 1;

    public void Grow(double to)
    {
        if (to == target) return;
        target = to;
        track.Settle(owner, size - to, offset =>
        {
            size = track.Running ? to + offset : to;
            owner.InvalidateVisual();
        }, Motion.Quick);
    }

    /// `wide` and `high`: its size at rest.
    public void Draw(DrawingContext dc, Palette p, Point middle, double wide, double high)
    {
        (wide, high) = (wide * size, high * size);
        double round = Math.Min(wide, high) / 2;
        var place = new Rect(middle.X - wide / 2, middle.Y - high / 2, wide, high);
        dc.DrawRoundedRectangle(p.ContrastTheme ? p.Text : p.Knob, null, place, round, round);
        if (p.ContrastTheme) return;
        // on a pale ground the thin edge alone tells it from the rail
        const double line = 1;
        place.Inflate(-line / 2, -line / 2);
        dc.DrawRoundedRectangle(null, new Pen(p.Edge, line), place, round - line / 2, round - line / 2);
    }
}
