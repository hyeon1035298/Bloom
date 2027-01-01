using System;
using System.Windows;
using System.Windows.Media;

namespace Bloom.Ui;

/// The moving ground of a choice. Neither movement nor press changes the hit boxes or the text.
internal sealed class ChoicePlate
{
    private readonly MotionTrack glide = new();
    internal bool Moving => glide.Running;
    private readonly GeometryDrawing plate = new();
    private readonly ScaleTransform scale = new();
    private MotionTrack? press;
    private Rect seen = Rect.Empty, target = Rect.Empty;
    private CornerRadius radius;

    /// Given where the rows paint their own ground at rest: the plate is then seen only on its way, and says here when it
    /// is there.
    internal Action? Landed { get; init; }

    internal void Hold(FrameworkElement owner, bool down)
    {
        double from = scale.ScaleX, to = down && Motion.Moves ? ControlMotion.PressScale : 1;
        press ??= new MotionTrack();
        press.Play(owner, from == to ? 0 : ControlMotion.PressMs, t =>
            scale.ScaleX = scale.ScaleY = Motion.Moves ? ControlMotion.Between(from, to, ControlMotion.Ease(t)) : 1);
    }

    public void Draw(DrawingContext dc, FrameworkElement owner, SmoothBorder? item, Brush brush, bool animate)
    {
        if (item is not { ActualWidth: > 0, ActualHeight: > 0, Visibility: Visibility.Visible } || !owner.IsAncestorOf(item))
        {
            glide.Stop();
            seen = target = Rect.Empty;
            return;
        }
        var box = new Rect(item.TranslatePoint(default, owner), item.RenderSize);
        bool reshape = radius != item.CornerRadius;
        radius = item.CornerRadius;
        if (box != target || !animate && glide.Running)
        {
            target = box;
            // In the sidebar, a change of scroll position is not a journey between two entries.
            if (animate && Motion.Moves && !seen.IsEmpty && Math.Abs(seen.Y - box.Y) <= 5 * box.Height)
            {
                var from = seen;
                glide.Play(owner, ControlMotion.GlideMs, t => Put(ControlMotion.Slide(from, box, t)), Landed is null ? null : Land);
            }
            else
            {
                glide.Stop();
                Put(box);
            }
        }
        else if (reshape) Put(seen);
        plate.Brush = Landed is null || glide.Running ? brush : null;
        dc.PushTransform(scale);
        dc.DrawDrawing(plate);
        dc.Pop();
    }

    private void Land()
    {
        plate.Brush = null;
        Landed!();
    }

    // Re-form the corners at the actual width. Scaling the destination would change the
    // radius on the first frame of a reversal from a short label to a long one.
    private void Put(Rect box)
    {
        seen = box;
        scale.CenterX = box.X + box.Width / 2;
        scale.CenterY = box.Y + box.Height / 2;
        plate.Geometry = SmoothBorder.Shape(box, radius);
    }
}
