using System;
using System.Collections.Generic;
using System.Linq;

namespace Bloom.Core;

/// A group stands in one rectangle. Its blocks need not be one branch of the tree: a column can go on past the group.
internal static class HomeGroups
{
    public static bool Whole(HomePage page, IReadOnlyCollection<string> keys) => Bounds(page, keys) is not null;

    /// The tracks and modules the group occupies. A missing or repeated key, or a free place, cannot belong to it.
    public static (int X, int End, int High)? Bounds(HomePage page, IReadOnlyCollection<string> keys)
    {
        if (keys.Count < 2 || keys.Contains(HomeSizing.Free)) return null;
        int[] tops = HomeCut.Tops(page.Places);
        int x = HomeGrid.Tracks, end = 0, top = int.MaxValue, foot = 0, area = 0, found = 0;
        for (int i = 0; i < tops.Length; i++)
        {
            var p = page.Places[i];
            if (!keys.Contains(p.Key)) continue;
            x = Math.Min(x, p.X);
            end = Math.Max(end, p.End);
            top = Math.Min(top, tops[i]);
            foot = Math.Max(foot, tops[i] + p.H);
            area += p.W * p.H;
            found++;
        }
        return found == keys.Count && area == (end - x) * (foot - top) ? (x, end, foot - top) : null;
    }

    /// Only the neighbours that make a whole rectangle with this block, nearest centres on the grid first.
    public static IReadOnlyList<string> Neighbours(HomePage page, string key)
    {
        if (key == HomeSizing.Free || page[key] is not { } own) return [];
        int[] tops = HomeCut.Tops(page.Places);
        int top = tops[Enumerable.Range(0, tops.Length).First(i => page.Places[i].Key == key)];
        List<(string Key, int Distance)> near = [];
        for (int i = 0; i < tops.Length; i++)
        {
            var p = page.Places[i];
            if (p.Key == HomeSizing.Free) continue;
            if (p.X == own.X && p.W == own.W && (tops[i] + p.H == top || top + own.H == tops[i])) near.Add((p.Key, own.H + p.H));
            if (tops[i] == top && p.H == own.H && (p.End == own.X || own.End == p.X)) near.Add((p.Key, own.W + p.W));
        }
        return [.. near.OrderBy(n => n.Distance).Select(n => n.Key)];
    }
}
