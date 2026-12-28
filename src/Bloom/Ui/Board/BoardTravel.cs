using System;
using System.Windows;
using Vector4 = System.Numerics.Vector4;

namespace Bloom.Ui.Board;

/// Zoom in log space, so going out covers the same ratios as coming in. A turn of the wheel adds to its
/// destination, not the last frame, and holds the world point under the pointer still throughout the turn.
internal sealed class BoardTravel(FrameworkElement surface, BoardViewport view, Action changed)
{
    private readonly MotionTrack focus = new(), wheel = new();
    private double wanted;

    public bool Running => focus.Running || wheel.Running;

    public void Stop()
    {
        focus.Stop();
        wheel.Stop();
    }

    public void Wheel(Point at, int delta)
    {
        focus.Stop();
        var hold = view.ScreenToWorld(at);
        wanted = Math.Clamp((wheel.Running ? wanted : view.Zoom) * Math.Pow(1.0015, delta), view.Least, view.Most);
        double target = wanted;
        float offset = (float)Math.Log(view.Zoom / target);
        wheel.Settle(surface, offset, d =>
        {
            if (d == offset && d != 0) return; // the first frame is already there
            view.SetZoom(target * Math.Exp(d));
            view.PanX = at.X - hold.X * view.Zoom;
            view.PanY = at.Y - hold.Y * view.Zoom;
            changed();
        }, Motion.Wheel);
    }

    public void To(double x, double y, double zoom, bool animate)
    {
        wheel.Stop();
        var mid = new Point(surface.RenderSize.Width / 2, surface.RenderSize.Height / 2);
        var was = view.ScreenToWorld(mid);
        var end = new Point((mid.X - x) / zoom, (mid.Y - y) / zoom);
        var offset = new Vector4((float)(was.X - end.X), (float)(was.Y - end.Y), (float)Math.Log(view.Zoom / zoom), 0);
        if (!animate) focus.Stop();
        focus.Settle(surface, animate ? offset : default, d =>
        {
            if (d == offset && d != default) return;
            view.SetZoom(zoom * Math.Exp(d.Z));
            view.PanX = d == default ? x : mid.X - (end.X + d.X) * view.Zoom;
            view.PanY = d == default ? y : mid.Y - (end.Y + d.Y) * view.Zoom;
            changed();
        });
    }
}
