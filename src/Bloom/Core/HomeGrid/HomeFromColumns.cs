using System;
using System.Collections.Generic;
using System.Linq;

namespace Bloom.Core;

/// A home kept in up to three columns (from before the grid), on the grid: its blocks in their order, every column at the
/// nearest track, every height at the nearest one it can have. Columns left empty at both sides make it narrower than the
/// window.
internal static class HomeFromColumns
{
    private const int LeastWide = 6;

    /// `blocks`: those on the home, in their order. `cuts`: where its `columns` part, as fractions of its width. `modules`: a
    /// block's height set by hand, in modules, by its key and tracks; null: it has the one it comes with.
    public static HomePage Page(IEnumerable<HomeWidget> blocks, int columns, IReadOnlyList<double> cuts, Func<HomeWidget, int?> modules, HomeFit fit, Func<HomeWidget, string?>? beside = null)
    {
        int[] at = Edges(columns, cuts);
        List<HomePlace> places = [];
        var list = blocks.ToList();
        foreach (var w in list)
        {
            var over = HomeCover.Of(w.Column ?? 0, Home.Span(w), columns);
            int x = at[over.First], wide = at[over.End] - x;
            var spec = fit.Spec(w.Identity, wide);
            places.Add(modules(w) is { } own ? new HomePlace(w.Identity, x, wide, Math.Max(spec.Least, own), true) : new HomePlace(w.Identity, x, wide, spec.Usual));
        }
        if (beside is not null) PartRuns(list, places, fit, beside);
        if (HomeCut.Tree(places) is not { } tree) return new HomePage([], fit.Room);
        int free = Math.Min(places.Min(p => p.X), HomeGrid.Tracks - places.Max(p => p.End));
        places = HomeCut.Flat(tree, places);
        var page = new HomePage(places, fit.Room, Math.Max(LeastWide, HomeGrid.Tracks - 2 * free));
        fit = fit.For(page);
        return page.Fill(fit, HomeWidths.Settle(tree, fit.Needs));
    }

    /// Give the members of a run adjacent tracks in their shared rectangle, wrapping when the next one won't fit.
    private static void PartRuns(List<HomeWidget> list, List<HomePlace> places, HomeFit fit, Func<HomeWidget, string?> beside)
    {
        HashSet<int> done = [];
        for (int i = 0; i < places.Count; i++)
        {
            if (done.Contains(i) || beside(list[i]) is not { } kind) continue;
            var first = places[i];
            List<int> row = [i];
            int used = fit.Needs(first.Key);
            for (int j = i + 1; j < places.Count; j++)
            {
                var next = places[j];
                if (next.End <= first.X || next.X >= first.End) continue;
                if (next.X != first.X || next.W != first.W || beside(list[j]) != kind) break;
                int needs = fit.Needs(next.Key);
                if (used + needs > first.W) break;
                row.Add(j);
                used += needs;
            }
            if (row.Count == 1) continue;
            int x = first.X, left = first.W - used;
            int own = row.Max(j => places[j].Own ? places[j].H : 0);
            for (int n = 0; n < row.Count; n++)
            {
                int j = row[n];
                var p = places[j];
                int w = fit.Needs(p.Key) + left / (row.Count - n);
                left -= w - fit.Needs(p.Key);
                var spec = fit.Spec(p.Key, w);
                places[j] = new HomePlace(p.Key, x, w, own != 0 ? Math.Max(own, spec.Least) : spec.Usual, own != 0);
                x += w;
                done.Add(j);
            }
        }
    }

    /// The track each column starts at, and the end: none without a track.
    private static int[] Edges(int columns, IReadOnlyList<double> cuts)
    {
        columns = Math.Clamp(columns, 1, HomeGrid.Tracks);
        var at = new int[columns + 1];
        at[columns] = HomeGrid.Tracks;
        for (int i = 1; i < columns; i++)
            at[i] = Math.Clamp((int)Math.Round(HomeGrid.Tracks * (i - 1 < cuts.Count ? cuts[i - 1] : (double)i / columns)), at[i - 1] + 1, HomeGrid.Tracks - (columns - i));
        return at;
    }
}
