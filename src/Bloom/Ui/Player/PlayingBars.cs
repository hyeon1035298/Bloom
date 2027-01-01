using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Bloom.Ui;

/// Bars that rise and fall in the place of the number of the song that is on, and stand still while it is paused.
internal sealed class PlayingBars : FrameworkElement
{
    private const double Bar = 2.5, Gap = 2, High = 16;

    /// The heights the bars stand at, how far each goes down as a part of that, and a turn's length. So few pictures a second
    /// are enough for bars of a few pixels, and cost the software renderer next to nothing.
    private static readonly double[] Tall = [6, 14, 10, 15, 7];
    private const double Low = 0.45, TurnMs = 2200;
    private const int Pictures = 12;

    private static readonly DependencyProperty TurnProperty = DependencyProperty.Register("Turn", typeof(double), typeof(PlayingBars),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    private readonly Brush ink;
    private readonly MinimizedWatch window;
    private AnimationClock? clock;
    private bool playing;

    public PlayingBars(Brush ink)
    {
        this.ink = ink;
        (Width, Height) = (Tall.Length * (Bar + Gap) - Gap, High);
        IsHitTestVisible = false;
        window = new MinimizedWatch(this, Follow);
        IsVisibleChanged += (_, _) => Follow();
    }

    public bool Playing
    {
        get => playing;
        set
        {
            if (value == playing) return;
            playing = value;
            Follow();
        }
    }

    private void Follow()
    {
        bool moves = playing && IsVisible && !window.Minimized && Motion.Moves;
        if (moves == clock is not null) return;
        DoubleAnimation? turn = moves ? new(0, 1, TimeSpan.FromMilliseconds(TurnMs)) : null;
        if (turn is not null) Timeline.SetDesiredFrameRate(turn, Pictures);
        Motion.Repeat(this, TurnProperty, ref clock, turn);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        double turn = clock is null ? 0 : (double)GetValue(TurnProperty);
        var bars = new List<Rect>(Tall.Length);
        for (int i = 0; i < Tall.Length; i++)
        {
            // each bar a part of a turn behind the one before
            double down = clock is null ? 0 : (1 - Math.Cos(2 * Math.PI * (turn * 2 + i * 0.37))) / 2, high = Tall[i] * (1 - (1 - Low) * down);
            bars.Add(new Rect(i * (Bar + Gap), (High - high) / 2, Bar, high));
        }
        StrokeRow.Draw(drawingContext, ink, bars, Bar / 2);
    }
}
