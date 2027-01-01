using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Bloom.Ui;

/// The new page is already in place. A short step shows from which side it came, unless building and laying out the
/// page took long enough to be seen as a wait, which a step would only add to. No extra layout or waiting for a view
/// opened from the keyboard.
internal sealed class PageTurn
{
    /// The longest a page may take from the press to its layout and still step in.
    private const int ReadyMs = 100;

    /// QA: the milliseconds gone since a press, so that a busy machine does not decide whether a page steps.
    internal static Func<long, double>? SinceForQa;

    private readonly MotionTrack track = new();
    private readonly TranslateTransform shift = new();
    private FrameworkElement? page;
    private Window? window;
    private long began;
    private int direction, duration;
    private bool upright;

    public long Begin(FrameworkElement host, bool changed)
    {
        Stop();
        return changed && host.IsVisible && Motion.ByPointer && Motion.Moves && !Glass.AwaitingFrame(Window.GetWindow(host))
            ? Stopwatch.GetTimestamp() : 0;
    }

    public void Show(FrameworkElement view, long start, int side, bool vertical = false, bool back = false)
    {
        if (start == 0 || side == 0 || Late(start) || !view.RenderTransform.Value.IsIdentity) return;
        (page, began, duration) = (view, start, back ? Motion.ExitMs : Motion.EnterMs);
        (direction, upright) = (Math.Sign(side), vertical);
        if (view.RenderTransform != shift) view.RenderTransform = shift;
        window = Window.GetWindow(view);
        if (window is not null) window.PreviewKeyDown += Key;
        view.IsVisibleChanged += Visibility;
        view.LayoutUpdated += Ready;
        view.InvalidateArrange();
    }

    private static bool Late(long start) => (SinceForQa?.Invoke(start) ?? Stopwatch.GetElapsedTime(start).TotalMilliseconds) > ReadyMs;

    private void Ready(object? sender, EventArgs e)
    {
        if (page is not { } view || !view.IsArrangeValid) return;
        view.LayoutUpdated -= Ready;
        if (!view.IsVisible || Late(began))
        {
            Stop();
            return;
        }
        var dpi = VisualTreeHelper.GetDpi(view);
        double scale = (upright ? dpi.DpiScaleY : dpi.DpiScaleX) * Theme.Scale;
        bool smooth = false;
        track.Play(view, duration, t =>
        {
            if (t == 0) smooth = track.CacheText(new Rect(view.RenderSize), scale);
            double step = direction * Motion.PageStep * (1 - Motion.Out(t));
            if (!smooth) step = Math.Round(step * scale) / scale;
            if (upright) shift.Y = step;
            else shift.X = step;
        }, Stop);
        track.Project();
    }

    private void Visibility(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (page is not { IsVisible: true }) Stop();
    }

    private void Key(object sender, KeyEventArgs e) => Stop();

    /// Late results must be readable immediately, even while the page is still travelling.
    public void Live() => track.Live();

    private void Stop()
    {
        if (page is null) return;
        track.Stop();
        page.LayoutUpdated -= Ready;
        page.IsVisibleChanged -= Visibility;
        if (window is not null) window.PreviewKeyDown -= Key;
        window = null;
        shift.X = shift.Y = 0;
        page = null;
    }
}
