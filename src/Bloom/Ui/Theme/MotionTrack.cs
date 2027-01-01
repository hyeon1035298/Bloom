using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Vector4 = System.Numerics.Vector4;

namespace Bloom.Ui;

/// One interruptible movement. The clock and the owner's events hold it only while it is visible and moving.
internal sealed class MotionTrack
{
    private FrameworkElement? owner;
    private Window? window;
    private double start;
    private double duration;
    private bool fading;
    private Action<double>? draw;
    private Action? done;
    private TranslateTransform? moving;
    private MovingText? text;
    private Vector4 velocity;
    private MotionPicture? picture;

    public bool Running => owner is not null;

    /// Draw from 0 to 1. A hidden owner or disabled motion goes straight to 1 and completes. A replacement, like
    /// Stop, leaves the last frame in place without calling done. A fade can run by itself in Reduced.
    public void Play(FrameworkElement owner, double ms, Action<double> draw, Action? done = null, bool fade = false)
    {
        Stop();
        var host = Window.GetWindow(owner);
        if (ms <= 0 || !double.IsFinite(ms) || !owner.IsVisible || !(fade ? Motion.Fades : Motion.Moves)
            || host?.WindowState == WindowState.Minimized || Glass.AwaitingFrame(host))
        {
            draw(1);
            done?.Invoke();
            return;
        }
        this.owner = owner;
        this.draw = draw;
        this.done = done;
        fading = fade;
        duration = ms / 1000;
        start = Motion.Time;
        window = host;
        owner.IsVisibleChanged += Visible;
        if (window is not null) window.StateChanged += State;
        Motion.Start(Step);
        draw(0);
    }

    /// After layout, translate from the last position seen minus the new resting position. Redirection of the
    /// same transform keeps the last frame's velocity; the transform belongs to this move alone.
    public void MoveFrom(FrameworkElement owner, TranslateTransform move, Vector offset, float pull = Motion.Place, Vector? speed = null,
        ScrollViewer? viewport = null, double target = 0)
    {
        var pace = speed is { } v ? new Vector4((float)v.X, (float)v.Y, 0, 0) : moving == move ? velocity : default;
        var spring = new MotionSpring(new Vector4((float)offset.X, (float)offset.Y, 0, 0), pace, pull);
        // Keep text moves on whole pixels. During a wheel glide, rounding the content as well as its
        // text makes scrolling pictures wait tens of milliseconds for the last pixel.
        var dpi = VisualTreeHelper.GetDpi(owner);
        double x = dpi.DpiScaleX * Theme.Scale, y = dpi.DpiScaleY * Theme.Scale;
        // A wheel reversal replaces the spring, not the window or the last picture already on screen.
        var retained = viewport is not null && this.owner == owner && picture is { Disposed: false } ? picture : null;
        if (retained is not null) picture = null;
        var words = viewport is not null && this.owner == owner && moving == move ? LeaveText() : null;
        Settle(owner, move, spring, at =>
        {
            move.X = Math.Round(at.X * x) / x;
            move.Y = viewport is not null && Motion.OnDisplayClock ? at.Y : Math.Round(at.Y * y) / y;
        });
        if (Running && viewport is not null)
        {
            // Include the words entering and leaving the viewport, even if the picture is interrupted.
            // The content's margin scrolls with it but lies outside its own coordinates.
            var passing = new Rect(viewport.HorizontalOffset - owner.Margin.Left, target - Math.Max(offset.Y, 0) - owner.Margin.Top,
                viewport.ViewportWidth, viewport.ViewportHeight + Math.Abs(offset.Y));
            if (words is null || !Motion.OnDisplayClock) CacheText(passing, y);
            else if (words.Follow(owner, passing, y))
            {
                HoldText(words);
                words = null;
            }
            if (window is Launcher launcher && launcher.IsResultList(viewport))
            {
                picture = retained ?? MotionPicture.Start(owner, duration, viewport);
                picture?.Redirect(offset.Y, target);
                retained = null;
            }
        }
        words?.Clear();
        retained?.Dispose();
    }

    public void Project()
    {
        if (owner is not null) picture = MotionPicture.Start(owner, duration);
    }

    public void Live()
    {
        picture?.Dispose();
        picture = null;
    }

    /// The picture and its resolution belong to this movement, including when the next input replaces it.
    internal bool CacheText(Rect viewport, double scale)
    {
        if (owner is null || !Motion.OnDisplayClock) return false;
        if (text is not null) return true;
        if (MovingText.Capture(owner, viewport, scale) is not { } words) return false;
        HoldText(words);
        return true;
    }

    private void HoldText(MovingText words)
    {
        text = words;
        Theme.Changed += Finish;
        Theme.ScaleChanged += ScaleChanged;
        if (window is not null) window.DpiChanged += DpiChanged;
    }

    /// The pictures without their owner: the caller clears them or gives them to the next movement.
    private MovingText? LeaveText()
    {
        if (text is not { } words) return null;
        Theme.Changed -= Finish;
        Theme.ScaleChanged -= ScaleChanged;
        if (window is not null) window.DpiChanged -= DpiChanged;
        text = null;
        return words;
    }

    private void DpiChanged(object sender, DpiChangedEventArgs e) => Finish();
    private void ScaleChanged(double before, double after) => Finish();

    /// One value's offset from its destination, for a knob or a length. As with a translation, draw the target
    /// plus the offset and use the position actually seen for the next change.
    public void Settle(FrameworkElement owner, double offset, Action<double> draw, float pull = Motion.Place)
    {
        Settle(owner, new Vector4((float)offset, 0, 0, 0), at => draw(at.X), pull);
    }

    /// Coupled values (the position and size of one plate, or the board's pan and zoom) take one turn together.
    public void Settle(FrameworkElement owner, Vector4 offset, Action<Vector4> draw, float pull = Motion.Place)
    {
        var spring = new MotionSpring(offset, this.owner == owner && moving is null ? velocity : default, pull);
        Settle(owner, null, spring, draw);
    }

    private void Settle(FrameworkElement owner, TranslateTransform? move, MotionSpring spring, Action<Vector4> draw)
    {
        Play(owner, spring.Moving ? spring.Seconds * 1000 : 0, t =>
        {
            var frame = spring.After(t * spring.Seconds);
            if (t < 1)
            {
                moving = move;
                velocity = frame.Velocity;
            }
            draw(frame.Offset);
        });
    }

    public void Stop()
    {
        if (owner is null) return;
        Live();
        LeaveText()?.Clear();
        owner.IsVisibleChanged -= Visible;
        if (window is not null) window.StateChanged -= State;
        Motion.Stop(Step);
        owner = null;
        window = null;
        draw = null;
        done = null;
        moving = null;
        velocity = default;
    }

    private void Visible(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (owner is { IsVisible: false }) Finish();
    }

    private void State(object? sender, EventArgs e)
    {
        if (window?.WindowState == WindowState.Minimized) Finish();
    }

    private void Step(double now)
    {
        // Another track may have replaced this one in the same tick.
        if (owner is null || now <= start) return;
        try
        {
            double t = (now - start) / duration;
            if (t >= 1 || !(fading ? Motion.Fades : Motion.Moves) || Glass.AwaitingFrame(window)) Finish();
            else
            {
                draw!(t);
                picture?.Stepped();
            }
        }
        catch
        {
            Stop();
            throw;
        }
    }

    private void Finish()
    {
        var last = draw;
        var completed = done;
        Stop();
        try { last?.Invoke(1); }
        finally { completed?.Invoke(); }
    }
}
