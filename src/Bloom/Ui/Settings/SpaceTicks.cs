using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace Bloom.Ui;

/// What takes the space, as a row of thin strokes: every part has its share of them, in the ink given for it.
internal sealed class SpaceTicks : FrameworkElement
{
    /// How wide a stroke is, from the start of one to the next, and how high it is.
    private const double Stroke = 2, Step = 6, High = 14;

    private readonly IReadOnlyList<(long Bytes, Brush Ink)> parts;

    public SpaceTicks(IReadOnlyList<(long Bytes, Brush Ink)> parts)
    {
        this.parts = parts;
        Height = High;
        IsHitTestVisible = false;
    }

    /// How many of `strokes` each part gets: one at the least where it has anything, and the largest what the rounding leaves.
    internal static int[] Shares(IEnumerable<long> parts, int strokes)
    {
        double all = Math.Max(1, parts.Sum());
        int[] shares = [.. parts.Select(p => p <= 0 ? 0 : Math.Max(1, (int)Math.Round(p / all * strokes)))];
        shares[Array.IndexOf(shares, shares.Max())] += strokes - shares.Sum();
        return shares;
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        // on whole pixels of the screen, where every stroke is as sharp and as wide as the next
        double pixels = VisualTreeHelper.GetDpi(this).DpiScaleX * Theme.Scale * Shots.Scale;
        double wide = Math.Max(1, Math.Round(Stroke * pixels)) / pixels;
        int strokes = (int)((ActualWidth - wide) / Step) + 1;
        if (ActualWidth < wide || strokes < parts.Count) return;
        int[] shares = Shares(parts.Select(p => p.Bytes), strokes);
        int first = 0;
        for (int part = 0; part < shares.Length; first += shares[part++])
            StrokeRow.Draw(drawingContext, parts[part].Ink, [.. Enumerable.Range(first, shares[part]).Select(i => new Rect(Math.Round(i * Step * pixels) / pixels, 0, wide, ActualHeight))], wide / 2);
    }
}
