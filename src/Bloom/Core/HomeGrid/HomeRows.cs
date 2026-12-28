using System;
using System.Collections.Generic;
using System.Linq;

namespace Bloom.Core;

/// A horizontal seam belongs to a pile. At a crossing the piles on the two sides have separate seams: taking both moves
/// the whole line, taking one leaves the other where it is. All who share a seam always get the very same movement.
internal static class HomeRows
{
    private sealed class Seam(int at, int from, int to)
    {
        public int At => at;
        public int From => from;
        public int To => to;
        public int By { get; set; }
    }

    public static HomePage? Pull(HomePage page, string key, bool head, double height, HomeFit fit, bool alone, out HomeLine? line)
    {
        line = null;
        if (page[key] is not { } own || !double.IsFinite(height) || page.Tree is not { } tree) return null;
        int sign = head ? -1 : 1;
        double wanted = sign * (Math.Clamp(height, fit.Spec(key, own.W).Least, HomeSpec.Most) - own.H);
        int by = (int)Math.Round(wanted, MidpointRounding.AwayFromZero);
        if (by == 0) return null;

        var tops = HomeCut.Tops(page.Places);
        var starts = page.Places.Select((p, i) => (p.Key, Top: tops[i])).ToDictionary(x => x.Key, x => x.Top);
        Dictionary<string, (Seam Top, Seam Foot)> edges = [];
        Seam first = new(0, 0, HomeGrid.Tracks), last = new(page.High, 0, HomeGrid.Tracks);
        List<Seam> seams = [first, last];
        Join(tree, 0, HomeGrid.Tracks, first, last);
        var (top, foot) = edges[key];
        var (held, other) = head ? (top, foot) : (foot, top);
        if (held == first) return null;

        int from = held.From, to = held.To;
        held.By = Math.Abs(by);
        if (!alone)
        {
            bool more;
            do
            {
                more = false;
                foreach (var seam in seams)
                {
                    if (seam.By != 0 || seam.At != held.At || seam.From > to || seam.To < from) continue;
                    from = Math.Min(from, seam.From);
                    to = Math.Max(to, seam.To);
                    seam.By = held.By;
                    more = true;
                }
            } while (more);
        }
        string[] keys = [.. page.Places.Where(p => edges[p.Key].Top.By > 0 || edges[p.Key].Foot.By > 0).Select(p => p.Key)];

        // A block gives down to its least. Only the rest goes on to the next seam, and eventually the end of the page.
        // A height set by hand passes the whole movement on, in either direction, unless it is the one being set.
        var least = page.Places.Select(p => fit.Spec(p.Key, p.W).Least).ToArray();
        for (int i = 0; i < least.Length; i++)
            if (page.Places[i].H < least[i]) return null;
        bool changed;
        do
        {
            changed = false;
            for (int i = 0; i < page.Places.Count; i++)
            {
                var p = page.Places[i];
                var (a, b) = edges[p.Key];
                if (by < 0) (a, b) = (b, a);
                if (p.Own && p.Key != key)
                {
                    if (a.By == b.By) continue;
                    a.By = b.By = Math.Max(a.By, b.By);
                }
                else
                {
                    int rest = a.By - (p.H - least[i]);
                    if (rest <= b.By) continue;
                    b.By = rest;
                }
                changed = true;
            }
        } while (changed);

        // Neither the top of the page nor the other edge of the block can move. Whatever reached one of them is the
        // excess of the pull, the same for all the seams (each passes on max(0, pull - what was given on its way)).
        int excess = Math.Max(first.By, other.By);
        int Shift(Seam seam) => Math.Sign(by) * Math.Max(0, seam.By - excess);
        if (Shift(held) == 0) return null;
        int at = held.At + Shift(held);
        string? caught = null;
        List<HomePlace> places = [];
        foreach (var p in page.Places)
        {
            var (a, b) = edges[p.Key];
            if (caught is null && Math.Abs(held.At + wanted - at) * HomeGrid.Module <= HomeLine.Near
                && (a.At == at && Shift(a) == 0 || b.At == at && Shift(b) == 0)) caught = p.Key;
            places.Add(p with { H = p.H + Shift(b) - Shift(a), Own = p.Own || p.Key == key });
        }
        line = new HomeLine(false, at, from, to, keys) { Caught = caught };
        return page with { Places = places, Room = fit.Room };

        void Join(HomeTree node, int x, int end, Seam above, Seam below)
        {
            switch (node)
            {
                case HomeTree.Block block:
                    edges.Add(block.Key, (above, below));
                    break;
                case HomeTree.Row row:
                    for (int i = 0; i < row.Parts.Count; i++)
                    {
                        Join(row.Parts[i], x, x + row.Tracks[i], above, below);
                        x += row.Tracks[i];
                    }
                    break;
                case HomeTree.Pile pile:
                    for (int i = 1; i < pile.Parts.Count; i++)
                    {
                        var seam = new Seam(starts[pile.Parts[i].Keys.First()], x, end);
                        seams.Add(seam);
                        Join(pile.Parts[i - 1], x, end, above, seam);
                        above = seam;
                    }
                    Join(pile.Parts[^1], x, end, above, below);
                    break;
            }
        }
    }
}
