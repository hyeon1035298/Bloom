using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace Bloom.Ui;

/// The small mark of something running: a faint ring with a quarter of it in `ink` going round. It turns only while on
/// screen (a hidden or minimized window's animations still tick) and stands still where 설정 > 애니메이션 keeps things from
/// moving.
internal sealed class WorkRing : Grid
{
    private const double TrackOpacity = 0.3, TurnMs = 1100;

    private readonly RotateTransform turn;
    private readonly MinimizedWatch window;
    private AnimationClock? turning;

    /// `track`: the ink's share in the ring the quarter goes round on.
    public WorkRing(double size, double thickness, Brush ink, double track = TrackOpacity)
    {
        Width = size;
        Height = size;
        double r = (size - thickness) / 2, c = size / 2;
        Children.Add(new Ellipse { Stroke = ink, StrokeThickness = thickness, Opacity = track }); // its stroke is inside its box, as the quarter's is
        turn = new RotateTransform(0, c, c);
        // a quarter from the top round to the right
        var quarter = new PathFigure { StartPoint = new Point(c, c - r) };
        quarter.Segments.Add(new ArcSegment(new Point(c + r, c), new Size(r, r), 0, false, SweepDirection.Clockwise, true));
        Children.Add(new Path
        {
            Width = size,
            Height = size,
            Stroke = ink,
            StrokeThickness = thickness,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            Data = new PathGeometry([quarter]),
            RenderTransform = turn,
        });
        window = new MinimizedWatch(this, Spin);
        IsVisibleChanged += (_, _) => Spin();
    }

    /// Started or stopped as it comes on screen or leaves it; a window maximized or restored leaves a turning ring as it is.
    private void Spin()
    {
        bool go = IsVisible && !window.Minimized && Motion.Moves;
        if (go == (turning is not null)) return;
        Motion.Repeat(turn, RotateTransform.AngleProperty, ref turning, go ? new DoubleAnimation(0, 360, TimeSpan.FromMilliseconds(TurnMs)) : null);
    }
}
