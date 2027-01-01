using System;
using System.Collections.Generic;
using System.Linq;

namespace Bloom.Core;

/// The kept list and the tree (HomeTree), one from the other.
internal static class HomeCut
{
    /// The module each block starts at: under those before it in the list that lie over a track of its own.
    public static int[] Tops(IReadOnlyList<HomePlace> places) => Array.ConvertAll(Tops(places, p => p.H), y => (int)y);

    private static double[] Tops(IReadOnlyList<HomePlace> places, Func<HomePlace, double> high)
    {
        Span<double> free = stackalloc double[HomeGrid.Tracks];
        free.Clear();
        var tops = new double[places.Count];
        for (int i = 0; i < tops.Length; i++)
        {
            var (first, end) = Within(places[i]);
            double top = 0;
            for (int t = first; t < end; t++) top = Math.Max(top, free[t]);
            tops[i] = top;
            for (int t = first; t < end; t++) free[t] = top + high(places[i]);
        }
        return tops;
    }

    /// The modules the home is high.
    public static int High(IReadOnlyList<HomePlace> places) => Tops(places).Zip(places, (top, p) => top + p.H).DefaultIfEmpty().Max();

    /// The tracks of a place, inside the home whatever a list edited by hand says.
    private static (int First, int End) Within(HomePlace p)
    {
        int first = Math.Clamp(p.X, 0, HomeGrid.Tracks - 1);
        return (first, Math.Clamp(p.X + p.W, first + 1, HomeGrid.Tracks));
    }

    private readonly record struct Box(string Key, int X, int End, double Top, double Foot);

    /// The tree of a list; null: an empty one. `exact`: by the lines the blocks are drawn at. Two of them in columns side by
    /// side can fall into the same row without being one line.
    public static HomeTree? Tree(IReadOnlyList<HomePlace> places, int from = 0, int to = HomeGrid.Tracks, bool exact = false)
    {
        if (places.Count == 0) return null;
        Func<HomePlace, double> high = exact ? p => p.Height + HomeGrid.Gap : p => p.H;
        double[] tops = Tops(places, high);
        return Slice([.. places.Select((p, i) => Within(p) is var (x, end) ? new Box(p.Key, x, end, tops[i], tops[i] + high(p)) : default)], from, to);
    }

    /// Lines from top to bottom are looked for first, so that two columns stay independent of each other and only their
    /// ends meet.
    private static HomeTree Slice(List<Box> boxes, int from, int to)
    {
        if (boxes.Count == 1) return new HomeTree.Block(boxes[0].Key);
        if (Columns(boxes, from, to) is { Count: > 1 } columns)
            return new HomeTree.Row(columns.ConvertAll(c => Slice(c.On, c.From, c.To)), HomeWidths.Share(to - from, columns.ConvertAll(c => c.To - c.From))!);
        List<HomeTree> parts = [];
        foreach (var band in Bands(boxes, from, to))
        {
            var part = Slice(band, from, to);
            if (part is HomeTree.Pile pile) parts.AddRange(pile.Parts);
            else parts.Add(part);
        }
        return new HomeTree.Pile(parts);
    }

    /// The columns between the tracks no block crosses; tracks nothing lies over are left out.
    private static List<(int From, int To, List<Box> On)> Columns(List<Box> boxes, int from, int to)
    {
        List<(int, int, List<Box>)> columns = [];
        int start = from;
        for (int t = from + 1; t <= to; t++)
        {
            if (t < to && boxes.Exists(b => b.X < t && t < b.End)) continue;
            if (boxes.FindAll(b => b.X >= start && b.X < t) is { Count: > 0 } on) columns.Add((start, t, on));
            start = t;
        }
        return columns;
    }

    /// Blocks no line from top to bottom parts, one group under another: what stands before a block as wide as all of them,
    /// it, and what stands after it; else over and under a level line none crosses. Laid like bricks they have neither: the
    /// longest start of the list that can be parted, and the rest.
    private static List<List<Box>> Bands(List<Box> boxes, int from, int to)
    {
        List<List<Box>> bands = [];
        List<Box> now = [];
        foreach (var b in boxes)
        {
            if (b.X != from || b.End != to)
            {
                now.Add(b);
                continue;
            }
            if (now.Count > 0) bands.Add(now);
            bands.Add([b]);
            now = [];
        }
        if (now.Count > 0) bands.Add(now);
        if (bands.Count > 1) return bands;
        foreach (double line in boxes.Select(b => b.Top).Order())
        {
            var over = boxes.FindAll(b => b.Top < line - HomePrecision.Epsilon);
            if (over.Count > 0 && over.TrueForAll(b => b.Foot < line + HomePrecision.Epsilon)) return [over, boxes.FindAll(b => !over.Contains(b))];
        }
        int n = boxes.Count - 1;
        while (n > 1 && Columns(boxes[..n], from, to).Count < 2) n--;
        return [boxes[..n], boxes[n..]];
    }

    /// The tree as the kept list, each block as wide as its place and otherwise as in `places`.
    public static List<HomePlace> Flat(HomeTree? tree, IReadOnlyList<HomePlace> places)
    {
        List<HomePlace> flat = [];
        if (tree is not null) Add(tree, 0, HomeGrid.Tracks);
        return flat;

        void Add(HomeTree node, int x, int w)
        {
            switch (node)
            {
                case HomeTree.Block block:
                    var place = places.First(p => p.Key == block.Key);
                    flat.Add(place with
                    {
                        X = x,
                        W = w,
                        LeftShift = x == place.X ? place.LeftShift : 0,
                        RightShift = x + w == place.End ? place.RightShift : 0,
                    });
                    break;
                case HomeTree.Pile pile:
                    foreach (var part in pile.Parts) Add(part, x, w);
                    break;
                case HomeTree.Row row:
                    for (int i = 0; i < row.Parts.Count; i++)
                    {
                        Add(row.Parts[i], x, row.Tracks[i]);
                        x += row.Tracks[i];
                    }
                    break;
            }
        }
    }
}
