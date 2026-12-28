using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Bloom.Ui;

/// Menus are already readable on the first frame. Only the card and its shadow grow, together.
internal sealed class MenuOpening
{
    private readonly MotionTrack track = new();
    // A picture can offset this same transform for a read without replacing it and invalidating layout.
    private readonly MatrixTransform scale = new();
    private FrameworkElement? cached;

    public void Open(FrameworkElement card, Point corner)
    {
        Finish();
        card.Opacity = 1;
        if (!Motion.ByPointer || !Motion.Moves) return;
        card.RenderTransformOrigin = corner;
        card.RenderTransform = scale;
        // In software every small change of scale otherwise paints the entire list and shadow again.
        // Keep only this bounded panel in a temporary picture. The final frame is live text again.
        if (card is ActionPanel && RenderOptions.ProcessRenderMode == System.Windows.Interop.RenderMode.SoftwareOnly && card.CacheMode is null)
        {
            cached = card;
            card.CacheMode = new BitmapCache();
            Theme.Changed += Finish;
            Theme.ScaleChanged += ScaleChanged;
        }
        track.Play(card, Motion.QuickMs, t =>
        {
            double size = Motion.Grow + (1 - Motion.Grow) * Motion.Out(t);
            scale.Matrix = new Matrix(size, 0, 0, size, 0, 0);
        }, Release);
        if (cached is not null) track.Project();
    }

    public void Finish()
    {
        Hold();
        scale.Matrix = Matrix.Identity;
    }

    // A closing panel keeps its current size, but its fade no longer needs the picture.
    public void Hold()
    {
        track.Stop();
        Release();
    }

    private void ScaleChanged(double before, double after) => Finish();

    private void Release()
    {
        if (cached is null) return;
        Theme.Changed -= Finish;
        Theme.ScaleChanged -= ScaleChanged;
        cached.ClearValue(UIElement.CacheModeProperty);
        cached = null;
    }

    /// The final placement counts: at a screen edge Windows can put the popup on the other side of its anchor.
    public static Point Corner(FrameworkElement card, UIElement? anchor)
    {
        var near = Mouse.GetPosition(card);
        if (anchor is { IsVisible: true } && PresentationSource.FromVisual(anchor) is not null)
        {
            var middle = new Point(anchor.RenderSize.Width / 2, anchor.RenderSize.Height / 2);
            near = card.PointFromScreen(anchor.PointToScreen(middle));
        }
        return new Point(near.X > card.ActualWidth / 2 ? 1 : 0, near.Y > card.ActualHeight / 2 ? 1 : 0);
    }
}
