using System;
using System.Collections.Generic;
using System.Linq;

namespace Bloom.Board.App;

/// A lab bundle's cards packed like a wall, as the taste canvas packs its pieces (extract-taste's canvas.js `pack`, MIT,
/// Copyright (c) 2026 Julien Thibeaut), so a bundle sits on the board as it sat in the lab: in order, each card takes the
/// highest free spot (then the leftmost), in a block about as wide as a screen is to its height.
internal static class LabWall
{
    /// The widest the block gets.
    public const double MaxRow = 3200;

    /// The block's width to height, roughly: √(area × Aspect), at least the widest card.
    private const double Aspect = 1.6;

    /// Each size's top-left, from (0, 0), with `gapX` and `gapY` between cards.
    public static List<(double X, double Y)> Pack(IReadOnlyList<(double W, double H)> sizes, double gapX, double gapY)
    {
        ArgumentNullException.ThrowIfNull(sizes);
        var spots = new List<(double X, double Y)>(sizes.Count);
        if (sizes.Count == 0) return spots;
        double area = sizes.Sum(s => (s.W + gapX) * (s.H + gapY));
        double row = Math.Min(MaxRow, Math.Max(Math.Sqrt(area * Aspect), sizes.Max(s => s.W)));
        // the lowest free y across x; the segment starting at 0 always takes a card, so every card finds a spot
        var sky = new List<(double X0, double X1, double Y)> { (0, double.PositiveInfinity, 0) };
        foreach (var (w, h) in sizes)
        {
            double bestX = 0, bestY = double.PositiveInfinity;
            foreach (var seg in sky)
            {
                double x = seg.X0;
                if (x > 0 && x + w > row) continue;
                double y = sky.Where(s => s.X1 > x && s.X0 < x + w).Max(s => s.Y);
                if (y < bestY || (y == bestY && x < bestX)) (bestX, bestY) = (x, y);
            }
            spots.Add((bestX, bestY));
            double x0 = bestX, x1 = bestX + w + gapX;
            var next = new List<(double X0, double X1, double Y)>();
            foreach (var s in sky)
            {
                if (s.X1 <= x0 || s.X0 >= x1) next.Add(s);
                else
                {
                    if (s.X0 < x0) next.Add((s.X0, x0, s.Y));
                    if (s.X1 > x1) next.Add((x1, s.X1, s.Y));
                }
            }
            next.Add((x0, x1, bestY + h + gapY));
            sky = [.. next.OrderBy(s => s.X0)];
        }
        return spots;
    }
}
