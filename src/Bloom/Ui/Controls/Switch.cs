using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace Bloom.Ui;

/// On/off switch (settings): an outlined track with a ring for a knob; on, the knob fills with the accent and moves
/// right, and a short lit line in the accent shows where it came from. A change after the first draw eases over 160 ms
/// (when Motion.Moves allows it); the first draw and a change while the switch is off screen snap.
/// 이슬 draws the other common switch: a filled capsule (faint off, the accent on) with a light round knob on a soft
/// shade riding from end to end (on an accent too light for it, the knob takes the accent's ink: DewInk.KnobOn), off a
/// thin ring just outside the knob (DewInk.KnobRing, light theme only); no glow or lit line. Its size and the click it
/// takes stay.
internal sealed class Switch : SmoothBorder
{
    private const double KnobSize = 14, Travel = 18, GlowShift = 5;

    // 이슬's knob and the room round it inside the 1 px edge kept for layout (40 × 22: 38 × 20 inside)
    private const double DewKnob = 18, DewGap = 1, DewTravel = 38 - DewKnob - 2 * DewGap;
    private readonly Ellipse knob, glow, shade, ring;
    private readonly Rectangle lit, litGlow;
    private readonly ScaleTransform litScale = new(1, 1), litGlowScale = new(1, 1);
    private bool on;

    /// Its width in both styles (a line with no switch keeps this much room to line up with one that has, OrderControls).
    public const double Wide = 40;

    public Switch(bool value)
    {
        Width = Wide;
        Height = 22;
        Role = () => Radii.Control(11, 22); // half the height: a pill, its ends round
        BorderThickness = new Thickness(1);
        var canvas = new Canvas();
        // the glows: the accent fading out round the knob and the line, drawn rather than an Effect (cheaper in lists)
        glow = new Ellipse { Width = KnobSize + 10, Height = KnobSize + 10, IsHitTestVisible = false };
        litGlow = new Rectangle { Width = Travel + 4, Height = 6, RadiusX = 3, RadiusY = 3, IsHitTestVisible = false };
        lit = new Rectangle { Width = Travel, Height = 2, RadiusX = 1, RadiusY = 1, IsHitTestVisible = false };
        knob = new Ellipse { Width = KnobSize, Height = KnobSize, StrokeThickness = 1.5 };
        shade = new Ellipse { Width = DewKnob, Height = DewKnob, IsHitTestVisible = false, Visibility = Visibility.Collapsed };
        Canvas.SetTop(shade, DewGap + 1); // a drop of 1 px under the knob
        // 1 px wide, just outside the knob: a stroke lies inside an Ellipse's bounds
        ring = new Ellipse { Width = DewKnob + 2, Height = DewKnob + 2, StrokeThickness = 1, IsHitTestVisible = false, Visibility = Visibility.Collapsed };
        Canvas.SetTop(ring, DewGap - 1);
        // the lit line grows out of its left end as the knob travels
        lit.RenderTransformOrigin = litGlow.RenderTransformOrigin = new Point(0, 0.5);
        lit.RenderTransform = litScale;
        litGlow.RenderTransform = litGlowScale;
        Canvas.SetLeft(litGlow, 4);
        Canvas.SetTop(litGlow, 7);
        Canvas.SetLeft(lit, 6);
        Canvas.SetTop(lit, 9);
        Canvas.SetTop(knob, 3);
        Canvas.SetTop(glow, -2);
        canvas.Children.Add(litGlow);
        canvas.Children.Add(lit);
        canvas.Children.Add(glow);
        canvas.Children.Add(shade);
        canvas.Children.Add(ring);
        canvas.Children.Add(knob);
        Child = canvas;
        VerticalAlignment = VerticalAlignment.Center;
        on = value;
        Restyle();
    }

    private bool dew; // drawn in 이슬 (as the style was when it was last painted)

    /// The style changed while it is shown: drawn again in the new one, where it is now.
    public override void Restyle()
    {
        base.Restyle();
        dew = UiStyle.Dew;
        knob.Width = knob.Height = dew ? DewKnob : KnobSize;
        knob.StrokeThickness = dew ? 0 : 1.5;
        Canvas.SetTop(knob, dew ? DewGap : 3);
        shade.Visibility = dew ? Visibility.Visible : Visibility.Collapsed;
        shade.Fill = Theme.P.Dew.KnobShade;
        ring.Stroke = Theme.P.Dew.KnobRing;
        Paint();
        Place(false);
    }

    public bool On
    {
        get => on;
        set
        {
            bool animate = IsLoaded && value != on && Motion.Moves;
            on = value;
            Paint();
            Place(animate);
        }
    }

    private void Paint()
    {
        if (dew)
        {
            Background = on ? Theme.P.Accent : Theme.P.Dew.Off;
            BorderBrush = null; // the edge's room stays, undrawn
            knob.Fill = on ? Theme.P.Dew.KnobOn : Theme.P.Dew.Knob;
            knob.Stroke = null;
            ring.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
            return;
        }
        ring.Visibility = Visibility.Collapsed;
        Background = Brushes.Transparent; // the whole track takes the click
        BorderBrush = on ? Theme.P.Edge : Theme.P.EdgeStrong;
        knob.Fill = on ? Theme.P.Accent : Brushes.Transparent;
        knob.Stroke = on ? Theme.P.Accent : Theme.P.TextFaint;
        lit.Fill = Theme.P.Accent;
        if (on)
        {
            var c = Theme.P.Accent.Color;
            glow.Fill = Glow(c, 0x8C);
            litGlow.Fill = Glow(c, 0x60);
        }
    }

    /// Puts the knob, its glow and the lit line where `on` says; `animate` eases them from where they were.
    private void Place(bool animate)
    {
        double x = dew ? (on ? DewGap + DewTravel : DewGap) : on ? 3 + Travel : 3, from = Canvas.GetLeft(knob);
        Clear();
        Canvas.SetLeft(knob, x);
        Canvas.SetLeft(shade, x);
        Canvas.SetLeft(ring, x - 1);
        Canvas.SetLeft(glow, x - GlowShift);
        var shown = on && !dew ? Visibility.Visible : Visibility.Hidden;
        lit.Visibility = litGlow.Visibility = glow.Visibility = shown;
        if (!animate) return;
        knob.BeginAnimation(Canvas.LeftProperty, Ease(from, x));
        if (dew)
        {
            shade.BeginAnimation(Canvas.LeftProperty, Ease(from, x));
            ring.BeginAnimation(Canvas.LeftProperty, Ease(from - 1, x - 1));
            return;
        }
        glow.BeginAnimation(Canvas.LeftProperty, Ease(from - GlowShift, x - GlowShift));
        double a = on ? 0 : 1, b = on ? 1 : 0;
        litScale.BeginAnimation(ScaleTransform.ScaleXProperty, Ease(a, b));
        glow.BeginAnimation(OpacityProperty, Ease(a, b));
        if (on)
        {
            litGlowScale.BeginAnimation(ScaleTransform.ScaleXProperty, Ease(a, b));
            return;
        }
        // off: the line shrinks back into its left end and the glow fades; they are hidden only once gone
        lit.Visibility = litGlow.Visibility = glow.Visibility = Visibility.Visible;
        var done = Ease(a, b);
        done.Completed += (_, _) =>
        {
            if (on) return;
            Clear();
            lit.Visibility = litGlow.Visibility = glow.Visibility = Visibility.Hidden;
        };
        litGlowScale.BeginAnimation(ScaleTransform.ScaleXProperty, done);
    }

    /// Drops running animations, so the values set after it hold.
    private void Clear()
    {
        knob.BeginAnimation(Canvas.LeftProperty, null);
        shade.BeginAnimation(Canvas.LeftProperty, null);
        ring.BeginAnimation(Canvas.LeftProperty, null);
        glow.BeginAnimation(Canvas.LeftProperty, null);
        glow.BeginAnimation(OpacityProperty, null);
        litScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        litGlowScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
    }

    /// 160 ms along cubic-bezier(0.22, 1, 0.36, 1), from `from` to `to`.
    private static DoubleAnimationUsingKeyFrames Ease(double from, double to)
    {
        var a = new DoubleAnimationUsingKeyFrames();
        a.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        a.KeyFrames.Add(new SplineDoubleKeyFrame(to, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(160)), new KeySpline(0.22, 1, 0.36, 1)));
        return Motion.Paced(a);
    }

    private static Brush Glow(Color c, byte alpha)
    {
        var b = new RadialGradientBrush(Color.FromArgb(alpha, c.R, c.G, c.B), Color.FromArgb(0, c.R, c.G, c.B));
        b.Freeze();
        return b;
    }
}
