using System;
using System.Windows;
using System.Windows.Media;

namespace Bloom.Ui;

/// What shows how much there is of a whole: what is left of a timer or a limit, a model's part of the tokens. One element
/// that draws itself, as a home holds a dozen and a timer's moves every second; a new share draws this alone again.
internal abstract class Gauge : FrameworkElement, IStyled
{
    private double share, lastInvalidated;
    private SolidColorBrush? fill, rest;

    protected Gauge() => IsHitTestVisible = false;

    /// 0…1.
    public double Share
    {
        get => share;
        set
        {
            double to = Math.Clamp(value, 0, 1);
            if (to == share) return;
            share = to;
            if (lastInvalidated is > 0 and < 1 && to is > 0 and < 1 && SameInk(lastInvalidated, to)) return;
            lastInvalidated = to;
            InvalidateVisual();
        }
    }

    /// How long the way is that it fills.
    protected virtual double Along => ActualWidth;

    protected virtual bool SameInk(double from, double to) => Along > 0 && Math.Abs(to - from) * Along < 0.5;

    /// The filled part's colour; none given: the accent.
    public SolidColorBrush? Fill
    {
        get => fill;
        set
        {
            fill = value;
            InvalidateVisual();
        }
    }

    /// The colour of the part still to be filled, where it does not lie on the theme's own grounds.
    public SolidColorBrush? Empty
    {
        get => rest;
        set
        {
            rest = value;
            InvalidateVisual();
        }
    }

    protected SolidColorBrush Ink => fill ?? Theme.P.Accent;

    protected SolidColorBrush Rest => rest ?? Theme.P.Track;

    /// The style, or the shape picked for gauges, is another one.
    public void Restyle() => InvalidateVisual();
}
