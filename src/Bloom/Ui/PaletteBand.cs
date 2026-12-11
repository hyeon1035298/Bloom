using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Bloom.Ui;

/// 컬러 팔레트's band: the swatches edge to edge in one row, each as wide as its colour's share of the picture, the picked
/// one wider, standing out above and below the others and drawn over them (its ring reaches past its edges).
internal sealed class PaletteBand : Panel
{
    /// Every colour gets at least Floor, so a colour of 1% stays wide enough to click and to show its HEX; the picked one
    /// gets Wide first, room for its name, its HEX large and its RGB. What is left is shared out by share. A launcher too
    /// narrow for that (ten colours at 760) shrinks the picked one first, down to Floor, then every colour alike.
    public const double Floor = 64, Wide = 260;

    /// How far the picked swatch stands out above and below the others, and how far its ring reaches past its edges.
    public const double Rise = 6, Ring = 4;

    private readonly IReadOnlyList<double> shares;
    private readonly int picked;

    /// Told each swatch's width once laid out, to show only what fits (a narrow one's RGB).
    public Action<int, double>? Fitted;

    public PaletteBand(IReadOnlyList<double> shares, int picked)
    {
        this.shares = shares;
        this.picked = picked;
    }

    /// The swatches' widths across `total`: Floor each (Wide the picked one), the rest by share (see Floor).
    internal static double[] Widths(IReadOnlyList<double> shares, int picked, double total)
    {
        int n = shares.Count;
        if (n == 0 || total <= 0) return new double[n];
        double floor = Math.Min(Floor, total / n);
        double wide = n == 1 ? total : Math.Clamp(total - floor * (n - 1), floor, Wide);
        double free = Math.Max(0, total - floor * (n - 1) - wide), sum = shares.Sum();
        var w = new double[n];
        for (int i = 0; i < n; i++) w[i] = (i == picked ? wide : floor) + (sum > 0 ? free * shares[i] / sum : free / n);
        return w;
    }

    protected override Size MeasureOverride(Size available)
    {
        double total = double.IsInfinity(available.Width) ? Wide * Children.Count : available.Width;
        var w = Widths(shares, picked, total);
        double h = double.IsInfinity(available.Height) ? 0 : available.Height;
        for (int i = 0; i < Children.Count && i < w.Length; i++)
        {
            Children[i].Measure(new Size(w[i], h));
            h = Math.Max(h, Children[i].DesiredSize.Height);
        }
        return new Size(total, h);
    }

    protected override Size ArrangeOverride(Size final)
    {
        var w = Widths(shares, picked, final.Width);
        double x = 0;
        for (int i = 0; i < Children.Count && i < w.Length; i++)
        {
            // the picked one at its full height and with room for its ring round it; the others between Rise and Rise
            var rect = i == picked ? new Rect(x - Ring, -Ring, w[i] + 2 * Ring, final.Height + 2 * Ring) : new Rect(x, Rise, w[i], Math.Max(0, final.Height - 2 * Rise));
            Children[i].Arrange(rect);
            SetZIndex(Children[i], i == picked ? 1 : 0);
            Fitted?.Invoke(i, w[i]);
            x += w[i];
        }
        return final;
    }
}
