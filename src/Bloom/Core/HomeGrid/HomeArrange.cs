using System;
using System.Collections.Generic;
using System.Linq;

namespace Bloom.Core;

/// A finished home: keep the order within each role, try the cuts between columns and take the one that asks least of
/// the blocks. No search is needed when a home already arranged opens.
internal static class HomeArrange
{
    public sealed record Block(string Key, bool Top = false, bool Lead = false, bool Foot = false, bool Spare = false);

    /// Leave room for a normal column on average. A narrower column beside a wide one can give up a little more.
    private const int UsualColumn = 330, LeastColumn = 270, FirstNarrowSearch = 9;
    private const int Line = 2, Near = 6, TooWide = 10, Single = 20;

    private static readonly int[][] Widths = [[12], [6, 6], [8, 4], [4, 8], [4, 4, 4], [3, 3, 3, 3]];

    /// Spare blocks enter in order only while something would otherwise stand too wide or too high, never at the cost of
    /// scrolling. The caller knows which block has a lead to show.
    public static HomePage Of(IReadOnlyList<Block> blocks, HomeFit fit)
    {
        Dictionary<(string Key, double Width), HomeSpec> specs = [];
        var cached = fit with { At = (key, w) => specs.TryGetValue((key, w), out var spec) ? spec : specs[(key, w)] = fit.At(key, w) };
        var all = blocks.DistinctBy(b => b.Key).ToList();
        var page = Best(all.FindAll(b => !b.Spare), cached);
        HashSet<string> spares = [];
        foreach (var spare in all.Where(b => b.Spare))
        {
            if (page.Places.Count > 0 && !page.Places.Any(p => p.W > cached.Spec(p.Key, p.W).Widest || p.H > cached.Spec(p.Key, p.W).Highest)) break;
            spares.Add(spare.Key);
            var more = Best(all.FindAll(b => !b.Spare || spares.Contains(b.Key)), cached);
            if (more.High > fit.Room) break;
            page = more;
        }
        var chosen = page.Rest(cached);
        return HomeTidy.Of(chosen, cached) ?? chosen;
    }

    private static HomePage Best(List<Block> blocks, HomeFit fit)
    {
        if (blocks.Count == 0) return new HomePage([], fit.Room);
        var lead = blocks.Find(b => b.Lead && !b.Top && !b.Foot);
        var plain = blocks.FindAll(b => !b.Top && !b.Foot && b != lead);
        HomeTree[] top = [.. blocks.Where(b => b.Top).Select(Leaf)];
        HomeTree[] foot = [.. blocks.Where(b => b.Foot && !b.Top).Select(Leaf)];
        HashSet<string> strips = [.. blocks.Where(b => b.Top || b.Foot).Select(b => b.Key)];
        HomePlace[] places = [.. blocks.Select(b => new HomePlace(b.Key, 0, 0, 0))];
        HomePage? best = null;
        double least = double.PositiveInfinity;
        int shortest = int.MaxValue;
        foreach (var tracks in Widths)
        {
            if (tracks.Length > 1 && (tracks.Length > plain.Count || HomeGrid.Wide(HomeGrid.Tracks / tracks.Length, fit.Track) < UsualColumn
                || HomeGrid.Wide(tracks.Min(), fit.Track) < LeastColumn)) continue;
            int[] cuts = new int[tracks.Length + 1];
            cuts[^1] = plain.Count;
            Cut(1);

            void Cut(int column)
            {
                if (column == tracks.Length)
                {
                    Try(Columns(plain, lead, tracks, cuts), tracks.Length);
                    return;
                }
                int from = cuts[column - 1] + 1, to = plain.Count - tracks.Length + column;
                if (plain.Count >= FirstNarrowSearch)
                {
                    int middle = Balanced(plain, lead, tracks, column, fit);
                    from = Math.Max(from, middle - 1);
                    to = Math.Min(to, middle + 1);
                }
                for (int at = from; at <= to; at++)
                {
                    cuts[column] = at;
                    Cut(column + 1);
                }
            }
        }
        return best!;

        void Try(HomeTree? body, int count)
        {
            List<HomeTree> parts = [.. top];
            if (body is not null) parts.Add(body);
            parts.AddRange(foot);
            HomeTree tree = parts.Count == 1 ? parts[0] : new HomeTree.Pile(parts);
            var flat = HomeCut.Flat(tree, places);
            double extra = count == 1 ? Single : 0;
            for (int i = 0; i < flat.Count; i++)
            {
                var p = flat[i];
                var spec = fit.Spec(p.Key, p.W);
                if (p.W < HomeGrid.Tracks && (p.W < fit.Needs(p.Key) || spec.Wide > HomeGrid.Wide(p.W, fit.Track))) return;
                flat[i] = p with { H = spec.Usual };
                extra += TooWide * Math.Max(0, p.W - spec.Widest);
            }

            // The same tables as HomePage.After. Fill the window or, if even the minima do not fit, just those minima.
            // Keep an opening or closing strip at its usual height unless this would make the home scroll.
            bool keep = strips.Count != 0 && body is not null;
            var heights = new HomeHeights(tree, flat, fit, fit.Room, keep ? strips : null);
            if (keep && heights.Most > fit.Room) heights = new HomeHeights(tree, flat, fit, fit.Room);
            int high = heights.Most;
            if (high > shortest) return;
            double cost = heights.At(high) + extra;
            if (high == shortest && cost >= least) return;
            var given = heights.Give(high);
            for (int i = 0; i < flat.Count; i++) flat[i] = flat[i] with { H = given[flat[i].Key] };
            int[] tops = HomeCut.Tops(flat);
            HashSet<int> ends = [];
            for (int i = 0; i < tops.Length; i++)
            {
                int end = tops[i] + flat[i].H;
                if (!ends.Add(end)) continue;
                cost += Line;
                if (ends.Contains(end - 1)) cost += Near;
                if (ends.Contains(end + 1)) cost += Near;
            }
            if (high == shortest && cost >= least - 1e-9) return;
            (best, least, shortest) = (new HomePage(flat, fit.Room), cost, high);
        }
    }

    private static HomeTree Leaf(Block block) => new HomeTree.Block(block.Key);

    /// A lead spans both columns of a pair. With three or more the last column starts beside it.
    private static HomeTree? Columns(List<Block> plain, Block? lead, int[] tracks, int[] cuts)
    {
        if (plain.Count == 0) return lead is null ? null : Leaf(lead);
        var columns = new HomeTree[tracks.Length];
        for (int i = 0; i < tracks.Length; i++)
        {
            int start = cuts[i], length = cuts[i + 1] - start;
            columns[i] = length == 1 ? Leaf(plain[start]) : new HomeTree.Pile([.. plain.GetRange(start, length).Select(Leaf)]);
        }
        if (lead is null) return columns.Length == 1 ? columns[0] : new HomeTree.Row(columns, tracks);
        if (columns.Length < 3) return new HomeTree.Pile([Leaf(lead), columns.Length == 1 ? columns[0] : new HomeTree.Row(columns, tracks)]);
        var left = new HomeTree.Row([.. columns.AsSpan(..^1)], [.. tracks.AsSpan(..^1)]);
        return new HomeTree.Row([new HomeTree.Pile([Leaf(lead), left]), columns[^1]], [HomeGrid.Tracks - tracks[^1], tracks[^1]]);
    }

    /// With many blocks try only the cuts either side of equal height, counting the lead over its columns.
    private static int Balanced(List<Block> plain, Block? lead, int[] tracks, int column, HomeFit fit)
    {
        int led = lead is null || tracks.Length < 3 ? 0 : fit.Spec(lead.Key, HomeGrid.Tracks - tracks[^1]).Usual;
        int sum = plain.Sum(b => fit.Spec(b.Key, tracks[0]).Usual);
        double goal = (sum - led) * column / (double)tracks.Length;
        int high = 0;
        for (int i = 0; i < plain.Count; i++)
        {
            int h = fit.Spec(plain[i].Key, tracks[0]).Usual;
            if (high + h / 2.0 >= goal) return Math.Clamp(i, column, plain.Count - tracks.Length + column);
            high += h;
        }
        return plain.Count - tracks.Length + column;
    }
}
