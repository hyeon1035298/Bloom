using System;
using System.Collections.Generic;
using System.Linq;

namespace Bloom.Core;

/// An edge of a block moved, always from the home as it was before (`page`), so that a way back leaves no trace. Each gives
/// null where nothing would move. A lower edge stays where it was put until the home is laid to rest (HomePage.Rest). The
/// sides have no edge to take while the home is folded (HomeFit.Folds).
internal static class HomeSizing
{
    /// The lower edge, the block then `height` modules high or as near to it as the blocks beside it can be: all that stands
    /// over the edge stays, what stands under the block gives way first, then the home's end.
    public static HomePage? Foot(HomePage page, string key, int height, HomeFit fit, bool alone = false) =>
        Foot(page, key, height, fit, out _, alone);

    public static HomePage? Foot(HomePage page, string key, double height, HomeFit fit, out HomeLine? line, bool alone = false) =>
        HomeRows.Pull(page, key, height, fit, alone, out line);

    /// The left or (`right`) right edge moved by `by` tracks to the right (less than 0: to the left), and with it the whole
    /// line it lies on: the column beyond it gives way down to its least width, then the one after it. With nothing beyond
    /// it the block alone gets narrower: what stands in the column beside comes down next to it if that opens a line
    /// through the home.
    public static HomePage? Side(HomePage page, string key, bool right, int by, HomeFit fit, bool alone = false) =>
        Side(page, key, right, by, fit, out _, alone);

    public static HomePage? Side(HomePage page, string key, bool right, int by, HomeFit fit, out HomeLine? line, bool alone = false, bool keepRows = false)
    {
        line = null;
        by = Math.Clamp(by, -HomeGrid.Tracks, HomeGrid.Tracks);
        if (by == 0 || page.Tree is not { } tree || tree.PathTo(key) is not { } path) return null;
        for (int depth = path.Length - 1; depth >= 0; depth--)
        {
            var parent = path.AsSpan(..depth);
            if (tree.At(parent) is not HomeTree.Row row || (right ? path[depth] == row.Parts.Count - 1 : path[depth] == 0)) continue;
            int cut = right ? path[depth] : path[depth] - 1;
            HomeTree? moved;
            IEnumerable<string> keys;
            if (alone && Stretch(page, key, row, cut, by, fit, out var split, out var middle))
            {
                if (split is null) return null;
                moved = tree.With(parent, split);
                keys = middle!;
            }
            else
            {
                keys = row.Parts[cut].Keys.Concat(row.Parts[cut + 1].Keys);
                if (Shift(row, cut, by, fit.Needs) is not { } tracks) return null;
                moved = tree.With(parent, new HomeTree.Row(row.Parts, tracks));
            }
            if (HomeWidths.Settle(moved, fit.Needs) is not { } wider || AtWidths(page, wider, fit, keepRows) is not { } next) return null;
            line = Along(next, key, right, keys);
            return next;
        }
        if (right != (by < 0) || Narrow(page, key, right, Math.Abs(by), fit) is not { } narrow) return null;
        line = Along(narrow, key, right, [key]);
        return narrow;
    }

    /// On an exact page straightening a column must not move a row. Refuse widths that need taller blocks.
    public static HomePage? AtWidths(HomePage page, HomeTree tree, HomeFit fit, bool keepRows)
    {
        if (!keepRows) return page.After(tree, fit);
        var places = HomeCut.Flat(tree, page.Places);
        return HomePrecision.Fits(places, fit) ? page with { Places = places } : null;
    }

    private static HomeLine Along(HomePage page, string key, bool right, IEnumerable<string> keys)
    {
        var own = page[key]!.Value;
        int at = right ? own.End : own.X;
        HashSet<string> moved = [.. keys];
        int[] tops = HomeCut.Tops(page.Places);
        int from = int.MaxValue, to = 0;
        List<string> on = [];
        string? caught = null;
        for (int i = 0; i < tops.Length; i++)
        {
            var p = page.Places[i];
            if (p.X != at && p.End != at) continue;
            if (moved.Contains(p.Key))
            {
                on.Add(p.Key);
                from = Math.Min(from, tops[i]);
                to = Math.Max(to, tops[i] + p.H);
            }
            else if (at is > 0 and < HomeGrid.Tracks) caught ??= p.Key;
        }
        return new HomeLine(true, at, from, to, on) { Caught = caught };
    }

    /// Where the two columns part at the same height they can be cut into rows. Only the row in the hand changes its
    /// tracks. False: there is no such cut. True with no split: the stretch cannot give any tracks.
    private static bool Stretch(HomePage page, string key, HomeTree.Row row, int cut, int by, HomeFit fit, out HomeTree? split, out IEnumerable<string>? middle)
    {
        split = null;
        middle = null;
        if (row.Parts[cut] is not HomeTree.Pile left || row.Parts[cut + 1] is not HomeTree.Pile right) return false;
        int[] tops = HomeCut.Tops(page.Places);
        var start = page.Places.Select((p, i) => (p.Key, Top: tops[i])).ToDictionary(x => x.Key, x => x.Top);
        int[] Starts(HomeTree.Pile pile) => [.. pile.Parts.Select(p => start[p.Keys.First()])];
        var l = Starts(left);
        var r = Starts(right);
        int fromLeft = 0, fromRight = 0, toLeft = l.Length, toRight = r.Length;
        for (int i = 1; i < l.Length; i++)
        {
            int j = Array.IndexOf(r, l[i]);
            if (j < 0) continue;
            if (l[i] <= start[key]) (fromLeft, fromRight) = (i, j);
            else
            {
                (toLeft, toRight) = (i, j);
                break;
            }
        }
        if (fromLeft == 0 && toLeft == l.Length) return false;
        HomeTree.Row Band(int i, int j, int endLeft, int endRight) =>
            new([Slice(left, i, endLeft), Slice(right, j, endRight)], [row.Tracks[cut], row.Tracks[cut + 1]]);
        var band = Band(fromLeft, fromRight, toLeft, toRight);
        if (Shift(band, 0, by, fit.Needs) is not { } tracks) return true;
        middle = band.Keys;
        List<HomeTree> bands = [];
        if (fromLeft > 0) bands.Add(Band(0, 0, fromLeft, fromRight));
        bands.Add(new HomeTree.Row(band.Parts, tracks));
        if (toLeft < l.Length) bands.Add(Band(toLeft, toRight, l.Length, r.Length));
        var pair = new HomeTree.Pile(bands);
        split = row.Parts.Count == 2 ? pair : new HomeTree.Row(
            [.. row.Parts.Take(cut), pair, .. row.Parts.Skip(cut + 2)],
            [.. row.Tracks.Take(cut), row.Tracks[cut] + row.Tracks[cut + 1], .. row.Tracks.Skip(cut + 2)]);
        return true;

        static HomeTree Slice(HomeTree.Pile pile, int i, int end) =>
            i + 1 == end ? pile.Parts[i] : new HomeTree.Pile([.. pile.Parts.Skip(i).Take(end - i)]);
    }

    /// The tracks of a row with the line after its part `line` moved; null: it can't move that way.
    private static int[]? Shift(HomeTree.Row row, int line, int by, Func<string, int> needs)
    {
        int[] tracks = [.. row.Tracks];
        int left = Math.Abs(by), step = Math.Sign(by);
        for (int i = by > 0 ? line + 1 : line; left > 0 && i >= 0 && i < tracks.Length; i += step)
        {
            int gives = Math.Clamp(tracks[i] - HomeWidths.Least(row.Parts[i], needs), 0, left);
            tracks[i] -= gives;
            left -= gives;
        }
        if (left == Math.Abs(by)) return null;
        tracks[by > 0 ? line : line + 1] += Math.Abs(by) - left;
        return tracks;
    }

    private static HomePage? Narrow(HomePage page, string key, bool right, int by, HomeFit fit)
    {
        var now = page[key]!.Value;
        int w = Math.Max(now.W - by, fit.Needs(key));
        if (w >= now.W) return null;
        var cut = page with { Places = [.. page.Places.Select(p => p.Key == key ? p with { X = right ? p.X : p.End - w, W = w } : p)] };
        if (cut.Tree is { } opened && HomeCut.Flat(opened, page.Places).First(p => p.Key == key).W == w && HomeWidths.Settle(opened, fit.Needs) is { } fits) return page.After(fits, fit);
        return null;
    }
}
