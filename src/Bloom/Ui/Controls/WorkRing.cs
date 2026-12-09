using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace Bloom.Ui;

/// The small mark of something running: a faint ring with a quarter of it in `ink` going round. It turns only while on
/// screen (a hidden or minimized window's animations still tick) and stands still where 설정 > 성능 keeps things from
/// moving.
internal sealed class WorkRing : Grid
{
    private const double TrackOpacity = 0.3, TurnMs = 1100;

    private readonly RotateTransform turn;
    private readonly MinimizedWatch window;
    private bool turning;

    public WorkRing(double size, double thickness, Brush ink)
    {
        Width = size;
        Height = size;
        double r = (size - thickness) / 2, c = size / 2;
        Children.Add(new Ellipse { Stroke = ink, StrokeThickness = thickness, Opacity = TrackOpacity, Margin = new Thickness(thickness / 2) });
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
        if (go == turning) return;
        turning = go;
        if (!go)
        {
            turn.BeginAnimation(RotateTransform.AngleProperty, null);
            return;
        }
        turn.BeginAnimation(RotateTransform.AngleProperty, Motion.Paced(new DoubleAnimation(0, 360, TimeSpan.FromMilliseconds(TurnMs)) { RepeatBehavior = RepeatBehavior.Forever }));
    }
}
