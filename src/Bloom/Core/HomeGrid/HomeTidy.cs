using System;
using System.Collections.Generic;
using System.Linq;

namespace Bloom.Core;

/// Straighten a home without changing which block stands where. Only here may a height set by hand give way.
internal static class HomeTidy
{
    private const int Rounds = 40;

    /// A place on a line, taken by the foot or the right side of a block.
    private readonly record struct End(string Key, int At, int From, int To);

    /// Null where nothing would change, including on an empty home.
    public static HomePage? Of(HomePage page, HomeFit fit)
    {
        if (page.Places.Count < 2) return null;
        fit = fit.Editing(page);
        bool exact = page.Exact;
        HashSet<string> own = [.. page.Places.Where(p => p.Own).Select(p => p.Key)];
        bool moved = page.Places.Any(p => p.Fine);
        var now = own.Count == 0 && !moved ? page : page.Unmarked() with
        {
            Places = [.. page.Places.Select(p => p with { Own = false, LeftShift = 0, RightShift = 0, Remainder = 0 })],
        };
        for (int i = 0; i < Rounds; i++)
        {
            var across = Lines(now, false);
            var down = Lines(now, true);
            var next = Level(now, fit, across, false, exact) ?? Level(now, fit, down, true, exact) ?? Equal(now, fit, down, exact);
            // Empty rows inside an exact block are not a gap between blocks.
            if (next is null && !exact) next = Designed(now, fit, across);
            if (next is null) break;
            moved = true;
            now = next;
        }
        if (!moved) return null;
        now = now with { Places = [.. now.Places.Select(p => p with { Own = own.Contains(p.Key) })] };
        now = exact ? now.AtEdges(fit) : now.Rest(fit);
        now = now with { Places = [.. now.Places.Select(p => Given(p, page[p.Key]!.Value))] };
        return now.Places.SequenceEqual(page.Places) || !page.KeepsPlates(now) ? null : now;
    }

    /// What a block was only lent at the end of its column is still that, however much of it there is now.
    private static HomePlace Given(HomePlace now, HomePlace was) =>
        was.Lent && was.Given < now.Height + HomeGrid.Gap ? now with { Given = was.Given } : now;

    /// The inner lines and their stretches. What meets at a crossing is one line.
    private static List<End> Lines(HomePage page, bool upright)
    {
        int[] tops = HomeCut.Tops(page.Places);
        int last = upright ? HomeGrid.Tracks : page.High;
        List<End> lines = [];
        foreach (var edge in page.Places.Select((p, i) => upright ? new End(p.Key, p.End, tops[i], tops[i] + p.H)
                     : new End(p.Key, tops[i] + p.H, p.X, p.End)).Where(e => e.At < last).OrderByDescending(e => e.At).ThenBy(e => e.From))
        {
            if (lines.Count > 0 && lines[^1].At == edge.At && lines[^1].To == edge.From) lines[^1] = lines[^1] with { To = edge.To };
            else lines.Add(edge);
        }
        return lines;
    }

    private static HomePage? Level(HomePage page, HomeFit fit, List<End> lines, bool upright, bool exact)
    {
        foreach (var lower in lines)
            foreach (var upper in lines)
            {
                if (lower.At != upper.At + 1 || lower.From < upper.To && upper.From < lower.To) continue;
                var up = Try(lower, -1, out double one);
                var down = Try(upper, 1, out double other);
                if (up is not null || down is not null) return one <= other ? up : down;
            }
        return null;

        HomePage? Try(End end, int by, out double price)
        {
            price = double.PositiveInfinity;
            if (lines.Exists(e => e.At == end.At && e != end)) return null;
            HomeLine? line;
            var next = upright ? HomeSizing.Side(page, end.Key, true, by, fit, out line, keepRows: exact)
                : HomeSizing.Foot(page, end.Key, page[end.Key]!.Value.H + by, fit, out line);
            if (next is null || line?.At != end.At + by || next.High != page.High || !page.KeepsPlates(next)) return null;
            if (Lines(next, upright).Select(e => e.At).Distinct().Count() >= lines.Select(e => e.At).Distinct().Count()) return null;
            if (!upright) next = next with { Places = [.. next.Places.Select(p => p with { Own = false })] };
            price = HomeHeights.Change(page, next, fit);
            return next;
        }
    }

    /// Only a row's own cuts may move to equal widths, not a cut another row already stands on.
    private static HomePage? Equal(HomePage page, HomeFit fit, List<End> down, bool exact)
    {
        var tree = page.Tree!;
        return Visit(tree, []);

        HomePage? Visit(HomeTree node, int[] path)
        {
            if (node is not HomeTree.Group group) return null;
            if (node is HomeTree.Row row && row.Tracks.Max() - row.Tracks.Min() is > 0 and <= 2)
            {
                int total = row.Tracks.Sum(), count = row.Parts.Count, width = total / count;
                if (total % count == 0 && row.Parts.All(p => HomeWidths.Least(p, fit.Needs) <= width) && MayMove(row, width))
                {
                    var even = tree.With(path, new HomeTree.Row(row.Parts, [.. Enumerable.Repeat(width, count)]));
                    if (HomeWidths.Settle(even, fit.Needs) is { } settled && HomeSizing.AtWidths(page, settled, fit, exact) is { } next
                        && !next.Same(page) && page.KeepsPlates(next)) return next;
                }
            }
            for (int i = 0; i < group.Parts.Count; i++)
                if (Visit(group.Parts[i], [.. path, i]) is { } changed) return changed;
            return null;
        }

        bool MayMove(HomeTree.Row row, int width)
        {
            int x = page[row.Keys.First()]!.Value.X, at = x;
            for (int i = 0; i < row.Tracks.Count - 1; i++)
            {
                at += row.Tracks[i];
                if (at != x + (i + 1) * width && down.Count(e => e.At == at) > 1) return false;
            }
            return true;
        }
    }

    /// A pair one over the other can share its modules differently if both then have a design and no other line breaks.
    private static HomePage? Designed(HomePage page, HomeFit fit, List<End> across)
    {
        var tops = HomeCut.Tops(page.Places);
        for (int i = 0; i < tops.Length; i++)
        {
            var p = page.Places[i];
            var s = fit.Spec(p.Key, p.W);
            if (s.Air(p.H) == 0) continue;
            for (int j = 0; j < tops.Length; j++)
            {
                var q = page.Places[j];
                if (p.X != q.X || p.W != q.W || tops[i] + p.H != tops[j] && tops[j] + q.H != tops[i]) continue;
                int at = Math.Max(tops[i], tops[j]);
                if (across.Exists(e => e.At == at && (e.From != p.X || e.To != p.End))) continue;
                var other = fit.Spec(q.Key, q.W);
                for (int d = 1; d <= HomeSpec.Most; d++)
                {
                    int by = s.Has(p.H + d) && other.Has(q.H - d) ? d : s.Has(p.H - d) && other.Has(q.H + d) ? -d : 0;
                    if (by == 0) continue;
                    HomePlace[] places = [.. page.Places];
                    places[i] = p with { H = p.H + by };
                    places[j] = q with { H = q.H - by };
                    var next = page with { Places = places };
                    if (page.KeepsPlates(next)) return next;
                }
            }
        }
        return null;
    }
}
