using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace Bloom.Ui;

/// How deep a thinking level goes among a model's levels: rising bars, lit up to it, which on the chosen row take the
/// accent.
internal sealed class LevelBars : FrameworkElement
{
    private const double BarWidth = 3, BarGap = 2, Lowest = 5, Highest = 14, Corner = 1;

    private readonly int lit, count;
    private bool chosen;

    /// The `lit`th of `count` levels.
    public LevelBars(int lit, int count)
    {
        this.lit = lit;
        this.count = Math.Max(1, count);
        Width = this.count * (BarWidth + BarGap) - BarGap;
        Height = Highest;
        IsHitTestVisible = false;
    }

    public void Choose(bool on)
    {
        if (chosen == on) return;
        chosen = on;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        var p = Theme.P;
        var ink = !chosen ? p.TextDim : p.Accent;
        List<Rect> on = [], rest = [];
        for (int i = 0; i < count; i++)
        {
            double tall = count == 1 ? Highest : Lowest + (Highest - Lowest) * i / (count - 1);
            (i < lit ? on : rest).Add(new Rect(i * (BarWidth + BarGap), Highest - tall, BarWidth, tall));
        }
        StrokeRow.Draw(dc, ink, on, Corner);
        StrokeRow.Draw(dc, p.Track, rest, Corner);
    }
}
