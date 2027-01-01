using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media.Animation;

namespace Bloom.Ui;

/// The movement of a part of a home block from what was last seen in its place to what it shows now. A home block is made
/// anew for other contents, so what was seen is kept by the place (`key`) and not by the element: one made in the place of
/// another goes on from the frame that one had reached. The same contents made anew stand still, and so does what comes up
/// with the launcher.
internal sealed class TokenMotion<T> where T : class
{
    /// How long after an element has left the home another one still takes its place, in milliseconds.
    private const long Replaced = 1000;

    /// The frame last seen in a place, whose it is, and since when that one is off the home (null: it is on it).
    private sealed class Place
    {
        public object? By;
        public T? Frame;
        public long? Gone;
    }

    private static readonly Dictionary<string, Place> Places = [];

    private readonly MotionTrack track = new();
    private readonly object me = new(); // not the element, which a place would keep alive
    private readonly FrameworkElement on;
    private readonly Place place;
    private readonly T rest;
    private readonly Func<T, (double Ms, Func<double, T> At)?> from;
    private readonly Action<T> draw;

    /// `on` shows `rest`, drawn at once. `from`: how it gets there from another frame, as long as that takes and the frame at
    /// each part of it from 0 to 1; null: the two look the same.
    public TokenMotion(FrameworkElement on, string key, T rest, Func<T, (double Ms, Func<double, T> At)?> from, Action<T> draw)
    {
        (this.on, this.rest, this.from, this.draw) = (on, rest, from, draw);
        if (!Places.TryGetValue(key, out var kept)) Places[key] = kept = new Place();
        place = kept;
        draw(rest);
        on.IsVisibleChanged += Visible;
    }

    private void Visible(object sender, DependencyPropertyChangedEventArgs e)
    {
        track.Stop();
        if (on.IsVisible)
        {
            var last = place.By != me && !(Environment.TickCount64 - place.Gone > Replaced) ? place.Frame : null;
            (place.By, place.Gone) = (me, null);
            if (last is not null && from(last) is { } way) track.Play(on, way.Ms, t => Put(t < 1 ? way.At(t) : rest));
            else Put(rest);
            return;
        }
        if (place.By != me) return; // another one is there already
        if (PresentationSource.FromVisual(on) is null)
        {
            place.Gone = Environment.TickCount64;
            return;
        }
        // the launcher was hidden, or the block: it comes back at rest
        (place.By, place.Frame) = (null, null);
        draw(rest);
    }

    private void Put(T frame)
    {
        if (place.By == me) place.Frame = frame;
        draw(frame);
    }
}

/// The curves the token blocks move by, each a part of the way at a part of the time.
internal static class TokenCurve
{
    private static readonly KeySpline CountTo = Of(0.25, 1, 0.5, 1), SettleTo = Of(0.22, 1, 0.36, 1), GlideTo = Of(0.25, 0.9, 0.3, 1);

    /// A number and the length it stands for; a bar of a chart; the ground of a choice.
    public static double Count(double t) => At(CountTo, t);
    public static double Settle(double t) => At(SettleTo, t);
    public static double Glide(double t) => At(GlideTo, t);

    private static double At(KeySpline curve, double t) => t <= 0 ? 0 : t >= 1 ? 1 : curve.GetSplineProgress(t);

    private static KeySpline Of(double x1, double y1, double x2, double y2)
    {
        var curve = new KeySpline(x1, y1, x2, y2);
        curve.Freeze();
        return curve;
    }
}
