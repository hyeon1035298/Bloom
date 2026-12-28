using System;
using System.Windows;
using System.Windows.Media;
using Vector4 = System.Numerics.Vector4;

namespace Bloom.Ui;

/// The moving ground of a choice. Kept by the row or the list, so a rebuilt set of items does not lose the place
/// where the ground was last seen. The items and their hit boxes never move.
internal sealed class ChoicePlate
{
    private readonly MotionTrack glide = new();
    private readonly MatrixTransform move = new();
    private Rect seen = Rect.Empty, target = Rect.Empty;

    public void Draw(DrawingContext dc, FrameworkElement owner, SmoothBorder? item, Brush brush, bool animate)
    {
        if (item is not { ActualWidth: > 0, ActualHeight: > 0 } || !owner.IsAncestorOf(item))
        {
            glide.Stop();
            seen = target = Rect.Empty;
            return;
        }
        var box = new Rect(item.TranslatePoint(default, owner), item.RenderSize);
        if (box != target || !animate)
        {
            target = box;
            if (animate && Motion.Moves && !seen.IsEmpty &&
                Math.Abs(seen.X - box.X) <= 5 * box.Width && Math.Abs(seen.Y - box.Y) <= 5 * box.Height)
            {
                var offset = new Vector4((float)(seen.X - box.X), (float)(seen.Y - box.Y),
                    (float)(seen.Width - box.Width), (float)(seen.Height - box.Height));
                var dpi = VisualTreeHelper.GetDpi(owner);
                double x = dpi.DpiScaleX * Theme.Scale, y = dpi.DpiScaleY * Theme.Scale;
                glide.Settle(owner, offset, d =>
                {
                    seen = new Rect(box.X + Math.Round(d.X * x) / x, box.Y + Math.Round(d.Y * y) / y,
                        Math.Max(0, box.Width + Math.Round(d.Z * x) / x), Math.Max(0, box.Height + Math.Round(d.W * y) / y));
                    Put();
                }, Motion.Quick);
            }
            else
            {
                glide.Stop();
                seen = box;
                Put();
            }
        }
        dc.PushTransform(move);
        dc.DrawGeometry(brush, null, SmoothBorder.Shape(new Rect(box.Size), item.CornerRadius));
        dc.Pop();
    }

    private void Put() => move.Matrix = new Matrix(seen.Width / target.Width, 0, 0, seen.Height / target.Height, seen.X, seen.Y);
}
