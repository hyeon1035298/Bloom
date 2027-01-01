using System;
using System.Collections.Generic;
using System.Linq;

namespace Bloom.Core;

/// A group stands in one rectangle. Its blocks need not be one branch of the tree: a column can go on past the group.
internal static class HomeGroups
{
    public static bool Whole(HomePage page, IReadOnlyCollection<string> keys) => Bounds(page, keys) is not null;

    /// Cut around each group before cutting inside it. This also handles a group
    /// spanning two columns that continue beyond it, with no shared parent node.
    public static HomeTree Together(HomePage page, IEnumerable<string[]> groups)
    {
        var tops = HomeCut.Tops(page.Places);
        var parts = page.Places.Select((p, i) => (Place: p, Top: tops[i])).ToList();
        bool exact = page.Level;
        var drawn = exact ? HomeCell.Read(page).ToDictionary(c => c.Key, c => c.Box) : null;
        Dictionary<string, HomeTree> inside = [];
        foreach (var keys in groups)
        {
            if (Bounds(page, keys) is not { } box) continue;
            var members = parts.FindAll(p => keys.Contains(p.Place.Key));
            inside.Add(keys[0], HomeCut.Tree([.. members.Select(p => p.Place)], box.X, box.End, exact)!);
            parts.RemoveAll(p => keys.Contains(p.Place.Key));
            double rest = drawn is null ? 0 : keys.Select(k => drawn[k]).Aggregate((a, b) => a.Union(b)).Height - box.High * HomeGrid.Module;
            parts.Add((new HomePlace(keys[0], box.X, box.End - box.X, box.High) { Remainder = rest }, members.Min(p => p.Top)));
        }
        if (inside.Count == 0) return HomeCut.Tree(page.Places, exact: exact)!;
        var tree = HomeCut.Tree([.. parts.OrderBy(p => p.Top).ThenBy(p => p.Place.X).Select(p => p.Place)], exact: exact)!;
        foreach (var (key, group) in inside) tree = tree.With(tree.PathTo(key)!, group);
        return tree;
    }

    /// The tracks and modules the group occupies. A missing or repeated key cannot belong to it.
    public static (int X, int End, int High)? Bounds(HomePage page, IReadOnlyCollection<string> keys)
    {
        if (keys.Count < 2) return null;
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
        if (found != keys.Count || area != (end - x) * (foot - top)) return null;
        if (page.Places.Any(p => p.Fine) && !Rectangle(page, keys)) return null;
        return (x, end, foot - top);
    }

    private static bool Rectangle(HomePage page, IReadOnlyCollection<string> keys)
    {
        Span<double> ends = stackalloc double[HomeGrid.Tracks];
        ends.Clear();
        double left = HomeGrid.Tracks, right = 0, top = double.PositiveInfinity, bottom = 0, area = 0;
        foreach (var p in page.Places)
        {
            double y = ends[p.X], h = p.Height + HomeGrid.Gap;
            ends[p.X..p.End].Fill(y + h);
            if (!keys.Contains(p.Key)) continue;
            // An outer strip belongs to its block.
            double a = p.X == 0 ? 0 : p.X + p.LeftShift, b = p.End == HomeGrid.Tracks ? p.End : p.End + p.RightShift;
            left = Math.Min(left, a);
            right = Math.Max(right, b);
            top = Math.Min(top, y);
            bottom = Math.Max(bottom, y + h);
            area += (b - a) * h;
        }
        return Math.Abs((right - left) * (bottom - top) - area) < HomePrecision.Epsilon;
    }

    /// At a T-junction a pair alone would leave a notch. Offer the smallest
    /// complete rectangle there and let the menu name every block it includes.
    public static IReadOnlyList<string[]> Neighbours(HomePage page, string key)
    {
        var blocks = HomeCell.Read(page);
        int at = blocks.FindIndex(b => b.Key == key);
        if (at < 0) return [];
        var own = blocks[at].Box;
        List<(string[] Keys, double Distance)> near = [];
        foreach (var block in blocks)
        {
            var box = block.Box;
            bool above = box.Beside(own, false, true) || box.Beside(own, false, false);
            if (!above && !box.Beside(own, true, true) && !box.Beside(own, true, false)) continue;
            var bounds = own.Union(box);
            HomeBox before;
            do
            {
                before = bounds;
                foreach (var other in blocks)
                    if (bounds.Overlaps(other.Box)) bounds = bounds.Union(other.Box);
            } while (bounds != before);
            string[] members = [.. blocks.Where(b => bounds.Covers(b.Box)).Select(b => b.Key)];
            if (!near.Exists(n => n.Keys.SequenceEqual(members)) && Whole(page, members))
                near.Add((members, above ? (own.Height + box.Height) / HomeGrid.Module : own.Width + box.Width));
        }
        return [.. near.OrderBy(n => n.Keys.Length).ThenBy(n => n.Distance).Select(n => n.Keys)];
    }
}
