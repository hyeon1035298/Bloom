using System;
using System.Collections.Generic;
using System.Numerics;
using System.Windows;
using System.Windows.Media;

namespace Bloom.Ui;

/// How what lies on the home goes from where it is seen to where it belongs while the home is edited. `panel` asks for the
/// place of each part as it arranges them (At, between Begin and End) and is arranged again every frame until all have
/// arrived. A part moves as on a spring that never swings past: sent elsewhere on its way it turns there without a jolt,
/// and parts sent off at the same time stay together. What the hand pulls along goes with it at once, and one that comes from
/// the hand, or from nothing, gets its size sooner than its place. Where nothing in Bloom moves (Motion.Moves) each is there at
/// once. `clock`: the time in seconds.
internal sealed class HomeGlide(FrameworkElement panel, Func<double>? clock = null)
{
    /// Where a part belongs; how far from there it was `Since` (left, top, width, height), and how fast that changed. `Grows`: what
    /// of its size it still lacks since it came.
    private sealed class Part
    {
        public Rect To;
        public MotionSpring Spring, Grows;
        public Vector4 Speed; // that of a hand, which it goes on with when it is sent somewhere
        public double Since;
        public bool Asked, New;

        public double Seconds => Math.Max(Spring.Moving ? Spring.Seconds : 0, Grows.Moving ? Grows.Seconds : 0);
    }

    private readonly Func<double> clock = clock ?? (() => Motion.Time);
    private readonly Dictionary<object, Part> parts = [];
    private readonly MotionTrack frames = new();
    private bool goes;
    private double pulled; // so far a hand pulled since the arranging before
    private double read, now; // the clock as last read, and the time the parts go by

    /// An arranging begins. `goes`: the parts go to their places; false: each is there at once, as are all of them the
    /// first time. `pulled`: the way of a hand that pulls at them since the arranging before: what changes by no more is there with it.
    public void Begin(bool goes, double pulled = 0)
    {
        this.pulled = pulled;
        double time = clock();
        now += Math.Min(time - read, Motion.LongestStep);
        read = time;
        this.goes = goes && Motion.Moves && parts.Count > 0;
        foreach (var part in parts.Values) part.Asked = false;
    }

    /// Where part `key`, which belongs at `to`, is seen now. One not seen before comes from `from` (null: it is there at once), or just
    /// as part `with` does that belongs there too. `quick`: it gets the size it is sent for sooner than its place, as one that comes.
    public Rect At(object key, Rect to, Rect? from = null, object? with = null, bool quick = false)
    {
        if (!parts.TryGetValue(key, out var part))
            parts[key] = part = with is not null && parts.TryGetValue(with, out var under) && under.To == to
                ? new Part { To = to, Spring = under.Spring, Grows = under.Grows, Since = under.Since }
                : new Part { To = goes ? from ?? to : to, New = true };
        if (part.Asked) return to; // a second one by the same name
        part.Asked = true;
        if (!goes) (part.To, part.Spring, part.Grows) = (to, default, default);
        else if (part.To != to)
            if (!part.New && Way(part.To, to) <= pulled) part.To = to; // what it still lacked is lacking there too
            else Send(part, to, quick || part.New);
        part.New = false;
        return Seen(part);
    }

    /// The most that one of its sides goes.
    internal static double Way(Rect from, Rect to) => Math.Max(Math.Max(Math.Abs(to.Left - from.Left), Math.Abs(to.Right - from.Right)),
        Math.Max(Math.Abs(to.Top - from.Top), Math.Abs(to.Bottom - from.Bottom)));

    /// The arranging is done: what was not asked for is gone, and frames come while a part is on its way.
    public void End()
    {
        double left = 0;
        foreach (var (key, part) in parts)
        {
            if (!part.Asked) parts.Remove(key);
            else left = Math.Max(left, part.Since + part.Seconds - now);
        }
        Moving = left > 0;
        if (!Moving) frames.Stop();
        else if (!frames.Running && panel.IsVisible) frames.Play(panel, left * 1000, Frame);
    }

    // The last frame arranges too. A part sent on meanwhile or held up by a slow frame asks for more time in End.
    private void Frame(double t)
    {
        if (t == 0) return; // already arranging
        if (t == 1)
        {
            var host = Window.GetWindow(panel);
            if (!panel.IsVisible || host?.WindowState == WindowState.Minimized || Glass.AwaitingFrame(host))
            {
                foreach (var part in parts.Values) (part.Spring, part.Grows) = (default, default);
                Moving = false;
            }
        }
        panel.InvalidateArrange();
    }

    /// A part is on its way, as last arranged.
    public bool Moving { get; private set; }

    /// What stands in `panel` and has `within` in it, or is it; null: nothing there does.
    public static FrameworkElement? PartOver(Visual panel, DependencyObject within)
    {
        DependencyObject? at = within;
        while (at is not null && VisualTreeHelper.GetParent(at) != panel) at = VisualTreeHelper.GetParent(at);
        return at as FrameworkElement;
    }

    /// Part `key` is seen at `seen` from now on, and goes to its place from there. `speed`: how fast it was then, a second.
    public void ComeFrom(object key, Rect seen, System.Windows.Vector speed = default) =>
        parts[key] = new Part { To = seen, Speed = new Vector4((float)speed.X, (float)speed.Y, 0, 0), New = true };

    /// All parts are seen `dy` lower than they were, and go to their places from there: the view was scrolled on by that at
    /// once.
    public void Shift(double dy)
    {
        if (!Motion.Moves) return;
        foreach (var part in parts.Values)
        {
            var left = part.Spring.After(now - part.Since);
            (part.Spring, part.Grows) = (new MotionSpring(left.Offset + new Vector4(0, (float)dy, 0, 0), left.Velocity), part.Grows.After(now - part.Since));
            part.Since = now;
        }
        panel.InvalidateArrange();
    }

    /// Whether there is a part `key`; where it was last seen, and where it belongs.
    public bool Knows(object key) => parts.ContainsKey(key);
    public Rect? SeenAt(object key) => parts.TryGetValue(key, out var part) ? Seen(part) : null;
    public Rect? PlaceOf(object key) => parts.TryGetValue(key, out var part) ? part.To : null;

    /// Nothing is known any more: the next arranging is a first one.
    public void Forget()
    {
        frames.Stop();
        Moving = false;
        parts.Clear();
    }

    private void Send(Part part, Rect to, bool quick)
    {
        var left = part.Spring.After(now - part.Since);
        var grows = part.Grows.After(now - part.Since);
        var by = new Vector4((float)(part.To.X - to.X), (float)(part.To.Y - to.Y), 0, 0);
        var size = new Vector4(0, 0, (float)(part.To.Width - to.Width), (float)(part.To.Height - to.Height));
        if (quick) grows = new MotionSpring(grows.Offset + size, grows.Velocity, Motion.Quick);
        else by += size;
        (part.To, part.Spring, part.Grows, part.Since) = (to, new MotionSpring(left.Offset + by, left.Velocity + part.Speed), grows, now);
        part.Speed = default;
    }

    private Rect Seen(Part part)
    {
        var off = part.Spring.After(now - part.Since).Offset + part.Grows.After(now - part.Since).Offset;
        return off == default ? part.To : new Rect(part.To.X + off.X, part.To.Y + off.Y, Math.Max(0, part.To.Width + off.Z), Math.Max(0, part.To.Height + off.W));
    }
}
