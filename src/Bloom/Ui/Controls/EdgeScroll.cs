using System;
using System.Windows;
using System.Windows.Controls;

namespace Bloom.Ui;

/// A drag held near an edge scrolls even when the pointer rests. This is direct manipulation, not an effect:
/// it keeps working with animations off. One per drag; stop it on drop, cancellation or lost capture.
internal sealed class EdgeScroll
{
    private const double Speed = 900; // dip/s at the edge
    private ScrollViewer? view;
    private Action? moved;
    private bool horizontal;
    private double depth, last;

    /// How far into either edge the pointer is, from -1 at the leading edge to +1 at the trailing one.
    public static double Depth(double at, double size, double band = 28)
    {
        if (size <= 0 || band <= 0) return 0;
        band = Math.Min(band, size / 2);
        if (at < band) return Math.Max(-1, at / band - 1);
        if (at > size - band) return Math.Min(1, (at - size) / band + 1);
        return 0;
    }

    /// Call on each pointer move. After each step, `moved` places the held item under the pointer again.
    public void Follow(ScrollViewer view, double depth, Action moved, bool horizontal = false)
    {
        if (this.view != view) Stop();
        this.depth = depth;
        this.horizontal = horizontal;
        if (depth == 0 || !view.IsVisible || !HasRoom(view))
        {
            Stop();
            return;
        }
        this.moved = moved;
        if (this.view is not null) return;
        this.view = view;
        last = Motion.Time;
        view.IsVisibleChanged += Visible;
        Motion.Start(Tick);
    }

    public void Stop()
    {
        if (view is null) return;
        Motion.Stop(Tick);
        view.IsVisibleChanged -= Visible;
        view = null;
        moved = null;
    }

    private void Visible(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (view is { IsVisible: false }) Stop();
    }

    private double Offset(ScrollViewer at) => horizontal ? at.HorizontalOffset : at.VerticalOffset;

    private bool HasRoom(ScrollViewer at) => depth < 0 ? Offset(at) > 0 :
        Offset(at) < (horizontal ? at.ScrollableWidth : at.ScrollableHeight);

    private void Tick(double now)
    {
        if (view is not { } at || now <= last) return;
        if (!HasRoom(at) || Window.GetWindow(at)?.WindowState == WindowState.Minimized)
        {
            Stop();
            return;
        }
        double before = Offset(at), to = before + Speed * depth * (now - last);
        last = now;
        if (horizontal) at.ScrollToHorizontalOffset(to);
        else at.ScrollToVerticalOffset(to);
        at.UpdateLayout();
        if (at == view && Offset(at) != before) moved?.Invoke();
    }
}
