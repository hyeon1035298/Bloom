using System;
using System.Windows;
using System.Windows.Media;

namespace Bloom.Ui;

/// A short message comes from the edge nearest to it and goes quietly where it is. No clock runs while it stays.
internal sealed class ToastMotion
{
    private readonly MotionTrack track = new();
    private readonly TranslateTransform shift = new();

    public void Enter(FrameworkElement card, bool above = false, bool notice = false)
    {
        card.RenderTransform = shift;
        double pixel = VisualTreeHelper.GetDpi(card).DpiScaleY * Theme.Scale;
        double from = above ? -Motion.Step : Motion.Step;
        track.Play(card, Motion.EnterMs, t =>
        {
            card.Opacity = Motion.Out(notice ? Math.Min(1, t * Motion.EnterMs / Motion.QuickMs) : t);
            shift.Y = Motion.Moves ? Math.Round(from * (1 - Motion.Out(t)) * pixel) / pixel : 0;
        }, fade: true);
    }

    public void Leave(FrameworkElement card, Action done)
    {
        double from = card.Opacity;
        track.Play(card, Motion.ExitMs, t => card.Opacity = from * (1 - t), done, fade: true);
    }

    public void Shift(FrameworkElement card, double distance)
    {
        card.Opacity = 1;
        card.RenderTransform = shift;
        track.MoveFrom(card, shift, new Vector(0, shift.Y + distance));
    }

    public void Stop()
    {
        track.Stop();
        shift.Y = 0;
    }
}
