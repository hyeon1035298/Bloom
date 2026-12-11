using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media;

namespace Bloom.Core;

/// The order 컬러 팔레트 shows and copies its colours in (Settings.PaletteOrder): as kept (by share, the largest first;
/// a palette collected in a screen pick in pick order), the smoothest path from the lighter end to the darker, by
/// lightness, or round the hue wheel. Only the view's order: the palette kept in colors.json stays as made.
internal static class SwatchOrder
{
    /// Settings.PaletteOrder's values; any other reads as Kept.
    public const string Kept = "share", Smooth = "smooth", Lightness = "light", Hue = "hue";

    /// The four in the order the view offers them.
    public static readonly string[] All = { Kept, Smooth, Lightness, Hue };

    /// Smooth's exact search keeps a table of 2^n × n paths: 10 colours (PaletteExtract.MaxCount) are 10,240 entries.
    /// Past this it orders by lightness instead, which is never reached today.
    public const int MostExact = 12;

    /// Below this OKLCH chroma a colour reads as a grey: Hue puts these after the coloured ones, light to dark.
    public const double GreyChroma = 0.03;

    /// Where Hue's wheel starts, in OKLCH degrees: between the pinks (about 0–7) and crimson (16; sRGB red is 29), so
    /// the reds lead and the pinks close the wheel after the purples.
    public const double HueStart = 10;

    /// A Settings.PaletteOrder value as an order (an unknown one reads as Kept).
    public static string Of(string? value) => Array.IndexOf(All, value) >= 0 ? value! : Kept;

    /// `colors` in `order`: the indexes of `colors` in the order shown.
    public static int[] Arrange(IReadOnlyList<Color> colors, string order)
    {
        var at = Enumerable.Range(0, colors.Count);
        var lch = colors.Select(Oklch.From).ToArray();
        return Of(order) switch
        {
            Smooth => Smoothest(colors),
            Lightness => at.OrderByDescending(i => lch[i].l).ToArray(),
            Hue => at.OrderBy(i => lch[i].c < GreyChroma ? 1 : 0)
                .ThenBy(i => lch[i].c < GreyChroma ? -lch[i].l : (lch[i].h - HueStart + 360) % 360)
                .ToArray(),
            _ => at.ToArray(),
        };
    }

    /// `colors` in `order`, with their shares.
    public static List<PaletteColor> Apply(IReadOnlyList<PaletteColor> colors, string order)
    {
        var at = Arrange(colors.Select(x => x.Color).ToList(), order);
        return at.Select(i => colors[i]).ToList();
    }

    /// The sum of the OKLab steps between neighbours: what Smooth makes as small as it can be.
    public static double Steps(IReadOnlyList<Color> colors)
    {
        double sum = 0;
        for (int i = 1; i < colors.Count; i++) sum += Oklch.Distance(colors[i - 1], colors[i]);
        return sum;
    }

    /// The open path through every colour with the smallest total OKLab step (Held-Karp over subsets, exact), turned to
    /// run from its lighter end to its darker. Ties go to the lower index, so the same colours give the same order.
    private static int[] Smoothest(IReadOnlyList<Color> colors)
    {
        int n = colors.Count;
        if (n <= 2 || n > MostExact) return Arrange(colors, Lightness);
        var d = new double[n, n];
        for (int i = 0; i < n; i++)
            for (int j = 0; j < n; j++) d[i, j] = Oklch.Distance(colors[i], colors[j]);
        int full = 1 << n;
        // cost[mask, last]: the shortest path through the colours in `mask` that ends at `last`; from[…] its step before
        var cost = new double[full, n];
        var from = new int[full, n];
        for (int m = 0; m < full; m++)
            for (int j = 0; j < n; j++) cost[m, j] = double.PositiveInfinity;
        for (int j = 0; j < n; j++)
        {
            cost[1 << j, j] = 0;
            from[1 << j, j] = -1;
        }
        for (int m = 1; m < full; m++)
            for (int last = 0; last < n; last++)
            {
                if ((m & (1 << last)) == 0 || double.IsPositiveInfinity(cost[m, last])) continue;
                for (int next = 0; next < n; next++)
                {
                    if ((m & (1 << next)) != 0) continue;
                    int grown = m | (1 << next);
                    double c = cost[m, last] + d[last, next];
                    if (c < cost[grown, next])
                    {
                        cost[grown, next] = c;
                        from[grown, next] = last;
                    }
                }
            }
        int end = 0;
        for (int j = 1; j < n; j++)
            if (cost[full - 1, j] < cost[full - 1, end]) end = j;
        var path = new int[n];
        for (int m = full - 1, k = n - 1, at = end; at >= 0; k--)
        {
            path[k] = at;
            int before = from[m, at];
            m &= ~(1 << at);
            at = before;
        }
        if (Oklch.From(colors[path[0]]).l < Oklch.From(colors[path[^1]]).l) Array.Reverse(path);
        return path;
    }
}
