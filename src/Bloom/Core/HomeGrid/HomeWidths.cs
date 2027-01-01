using System;
using System.Collections.Generic;
using System.Linq;

namespace Bloom.Core;

/// How the parts of a row share its tracks: always all of them, so nothing stays free at a side. `needs`: the tracks a
/// block takes at the least in the window as wide as it is now.
internal static class HomeWidths
{
    /// `total` tracks shared out as `wishes` are to each other, none under its `least` (null: one each), what is over by the
    /// largest rests; null: there are not enough.
    public static int[]? Share(int total, IReadOnlyList<int> wishes, IReadOnlyList<int>? least = null)
    {
        int Least(int i) => least?[i] ?? 1;
        if (Enumerable.Range(0, wishes.Count).Sum(Least) > total) return null;
        var got = new int[wishes.Count];
        var open = Enumerable.Range(0, wishes.Count).ToList();
        int left = total, whole = wishes.Sum();
        while (open.FindAll(i => left * wishes[i] < Least(i) * whole) is { Count: > 0 } low)
        {
            foreach (int i in low)
            {
                got[i] = Least(i);
                left -= got[i];
                whole -= wishes[i];
                open.Remove(i);
            }
        }
        foreach (int i in open) got[i] = left * wishes[i] / whole;
        int over = left - open.Sum(i => got[i]);
        foreach (int i in open.OrderByDescending(i => left * wishes[i] % whole).Take(over)) got[i]++;
        return got;
    }

    /// The tracks `node` needs.
    public static int Least(HomeTree node, Func<string, int> needs) => node switch
    {
        HomeTree.Row row => row.Parts.Sum(p => Least(p, needs)),
        HomeTree.Pile pile => pile.Parts.Max(p => Least(p, needs)),
        HomeTree.Block block => needs(block.Key),
        _ => 1,
    };

    /// The tree with every row as wide as its place; null: a block would have less than it needs.
    public static HomeTree? Settle(HomeTree node, Func<string, int> needs, int tracks = HomeGrid.Tracks)
    {
        if (node is HomeTree.Block block) return needs(block.Key) <= tracks ? block : null;
        var group = (HomeTree.Group)node;
        int[]? wide = null;
        if (group is HomeTree.Row row && (wide = Share(tracks, row.Tracks, [.. row.Parts.Select(p => Least(p, needs))])) is null) return null;
        var parts = new HomeTree[group.Parts.Count];
        for (int i = 0; i < parts.Length; i++)
        {
            if (Settle(group.Parts[i], needs, wide?[i] ?? tracks) is not { } part) return null;
            parts[i] = part;
        }
        return wide is null ? new HomeTree.Pile(parts) : new HomeTree.Row(parts, wide);
    }

    /// For a window too narrow for a row: its parts on as few lines as hold them, in their order. For showing alone: what is
    /// kept stays, and a window made wide again shows the home as it was arranged.
    public static HomeTree Fold(HomeTree node, Func<string, int> needs, int tracks = HomeGrid.Tracks)
    {
        if (node is HomeTree.Pile pile) return HomeTree.Tidy(new HomeTree.Pile([.. pile.Parts.Select(p => Fold(p, needs, tracks))]))!;
        if (node is not HomeTree.Row row) return node;
        int[] least = [.. row.Parts.Select(p => Math.Min(tracks, Least(p, needs)))];
        List<List<int>> lines = [];
        int taken = 0;
        for (int i = 0; i < least.Length; i++)
        {
            if (lines.Count == 0 || taken + least[i] > tracks)
            {
                lines.Add([]);
                taken = 0;
            }
            lines[^1].Add(i);
            taken += least[i];
        }
        return HomeTree.Tidy(new HomeTree.Pile(lines.ConvertAll(line =>
        {
            int[] wide = Share(tracks, line.ConvertAll(i => row.Tracks[i]), line.ConvertAll(i => least[i]))!;
            return (HomeTree)new HomeTree.Row(line.Select((i, at) => Fold(row.Parts[i], needs, wide[at])).ToArray(), wide);
        })))!;
    }
}
