using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using static Bloom.Core.HomePart;
using static Bloom.Core.HomePlanLayout;
using static Bloom.Core.HomePrecision;

namespace Bloom.Core;

/// The parts of a home from where its blocks are drawn.
internal static class HomePlanCut
{
    /// The plan with its parts cut anew from its boxes, as it stands once it is let go. Nothing moves.
    public static HomePlan Settle(this HomePlan plan) => plan.Root is not { } root ? plan
        : Of([.. root.Blocks], Plates(root), plan.Boxes, plan.Room, plan) ?? plan;

    /// Whether a page can hold the plan, in some cut of its boxes: every block has as many whole tracks as it needs.
    public static bool Holds(this HomePlan plan) => plan.Root is not { } root || Whole(root, plan.Fit) <= HomeGrid.Tracks
        || Slice(root.Blocks.Select(b => new Piece(plan.Boxes[b.Key], b)), Plates(root), bands: true) is { } cut && Whole(cut, plan.Fit) <= HomeGrid.Tracks;

    /// None is in another one: a plate that was put into one dissolves there.
    public static IEnumerable<(string Id, string[] Keys)> Plates(HomePart part) => part is not Line line ? []
        : part.Group is { } id ? [(id, [.. part.Keys])] : line.Parts.SelectMany(Plates);

    public static bool Same(IEnumerable<(string Id, string[] Keys)> plates, IReadOnlyCollection<(string Id, string[] Keys)> others) =>
        plates.ToArray() is var own && own.Length == others.Count && own.All(p => others.Any(o => o.Id == p.Id && o.Keys.ToHashSet().SetEquals(p.Keys)));

    /// The parts of a home cut in whole tracks. `block`: a block by its key.
    public static HomePart Parts(HomeTree tree, Func<string, Block> block) => tree switch
    {
        HomeTree.Row row => new Row([.. row.Parts.Select(p => Parts(p, block))], [.. row.Tracks.Select(t => (double)t)]),
        HomeTree.Pile pile => new Pile([.. pile.Parts.Select(p => Parts(p, block))]),
        _ => block(((HomeTree.Block)tree).Key),
    };

    /// A plan like `like` of `blocks`, which stand in `boxes`. Lines from top to bottom are looked for first, and level bands
    /// that share one are columns side by side: what stands under a block that leaves one then comes up by itself.
    /// Null: no lines part these boxes.
    public static HomePlan? Of(IReadOnlyList<Block> blocks, IEnumerable<(string Id, string[] Keys)> plates, IReadOnlyDictionary<string, HomeBox> boxes, double room, HomePlan like)
    {
        var pieces = blocks.Select(b => new Piece(boxes[b.Key], b));
        var groups = plates.ToArray();
        var cut = Slice(pieces, groups, bands: false);
        // The page is saved in whole tracks. Where these cannot hold columns side by side the bands stay bands.
        if (cut is not null && Whole(cut, like.Fit) > HomeGrid.Tracks) cut = Slice(pieces, groups, bands: true);
        if (cut is null) return null;
        return like.With(cut, room).In(boxes);
    }

    /// `plan`, whose blocks stand in `boxes` already, so that it draws them there.
    public static HomePlan In(this HomePlan plan, IReadOnlyDictionary<string, HomeBox> boxes)
    {
        double high = boxes.Values.Max(b => b.Bottom), room = plan.Room > 0 ? Math.Max(plan.Room, high) : 0;
        var drawn = With(plan.Root!, plan.Room);
        // Cut differently, automatic heights would give way to the window differently. They keep the height they are drawn with,
        // and a home that is higher than its window all the same is measured by its own height from now on.
        if (!drawn.Stands(boxes)) drawn = With(plan.Root!.Map(b => b.Own ? b : b with { High = Math.Min(b.High, boxes[b.Key].Height) }), room);
        return drawn.Stands(boxes) ? drawn : plan.With(plan.Root!.Map(b => b with { High = boxes[b.Key].Height }), room);

        // Whatever lent the last block of the whole home its height may have nothing to show now.
        HomePlan With(HomePart cut, double room) => plan.With(Stretch(Keep(cut, HomeGrid.Tracks, boxes, plan.Fit), HomeGrid.Tracks, high, plan.Fit), room);
    }

    /// A part that is cut already, and where it stands.
    private readonly record struct Piece(HomeBox Box, HomePart Part);

    private static HomePart? Slice(IEnumerable<Piece> blocks, IEnumerable<(string Id, string[] Keys)> plates, bool bands)
    {
        List<Piece> pieces = [.. blocks];
        foreach (var (id, keys) in plates)
        {
            var members = pieces.FindAll(p => p.Part is Block b && keys.Contains(b.Key));
            if (Slice(members, bands) is not { } plate) return null;
            pieces.RemoveAll(members.Contains);
            pieces.Add(new Piece(members.Select(p => p.Box).Aggregate((a, b) => a.Union(b)), plate with { Group = id }));
        }
        return Slice(pieces, bands);
    }

    private static HomePart? Slice(List<Piece> pieces, bool bands)
    {
        if (pieces.Count == 1) return pieces[0].Part;
        var columns = Joined(Runs(pieces, across: true), pieces.Max(p => p.Box.Bottom));
        var levels = Runs(pieces, across: false);
        if (columns.Count > 1 && !(bands && levels.Count > 1))
        {
            if (Slices(columns, bands) is not { } parts) return null;
            double[] starts = [.. columns.Select(run => run.Min(p => p.Box.Left)), pieces.Max(p => p.Box.Right)];
            return new Row(parts, [.. columns.Select((_, i) => starts[i + 1] - starts[i])]);
        }
        if (!bands)
            for (int i = 1; i < levels.Count; i++)
            {
                List<Piece> both = [.. levels[i - 1], .. levels[i]];
                if (Runs(both, across: true).Count < 2 || levels[i - 1].Exists(p => Lent(p) && p.Box.Bottom > levels[i - 1].Max(q => q.Box.Bottom) - Epsilon)) continue;
                levels[i - 1] = both;
                levels.RemoveAt(i--);
            }
        return levels.Count > 1 && Slices(levels, bands) is { } piles ? new Pile(piles) : null;
    }

    /// Whether a block is higher than a hand can make one. Only the end of a column is lent so much, so it has to stay one.
    private static bool Lent(Piece piece) => piece.Part is Block && piece.Box.Height > Most + Epsilon;

    /// The columns, but as one those beside each other that share the line under such a block, where the home goes on under it.
    private static List<List<Piece>> Joined(List<List<Piece>> columns, double bottom)
    {
        for (int i = 0; i < columns.Count; i++)
            if (columns[i].Find(p => Lent(p) && p.Box.Bottom < bottom - Epsilon) is { Part: not null } lent)
            {
                bool Ends(int at) => at >= 0 && at < columns.Count && !columns[at].Exists(p => p.Box.Top < lent.Box.Bottom - Epsilon && p.Box.Bottom > lent.Box.Bottom + Epsilon);
                int from = i, to = i;
                while (Ends(from - 1)) from--;
                while (Ends(to + 1)) to++;
                columns = [.. columns[..from], [.. columns[from..(to + 1)].SelectMany(c => c)], .. columns[(to + 1)..]];
                i = from;
            }
        return columns;
    }

    private static ImmutableArray<HomePart>? Slices(List<List<Piece>> runs, bool bands)
    {
        List<HomePart> parts = [];
        foreach (var run in runs)
        {
            if (Slice(run, bands) is not { } part) return null;
            parts.Add(part);
        }
        return [.. parts];
    }

    /// The pieces in runs that do not overlap along one direction.
    private static List<List<Piece>> Runs(List<Piece> pieces, bool across)
    {
        List<List<Piece>> runs = [];
        double end = double.NegativeInfinity;
        foreach (var piece in pieces.OrderBy(p => p.Box.Start(across)))
        {
            if (piece.Box.Start(across) >= end - Epsilon) runs.Add([]);
            runs[^1].Add(piece);
            end = Math.Max(end, piece.Box.End(across));
        }
        return runs;
    }

    /// The block with a height. Back at the one it had before a hand gave it one it is automatic again.
    private static Block Given(Block b, double high, double wide, HomeFit fit) => b.Automatic is not { } old || !HomePlanShape.Near(high, old)
        ? b with { High = high } : b with { High = high, Own = false, Automatic = null, Open = b.Open ?? (Closed(b, wide, fit) ? high : null) };

    /// A block that ended a column and now stands in the middle of one keeps the height it is drawn with.
    private static HomePart Keep(HomePart part, double wide, IReadOnlyDictionary<string, HomeBox> boxes, HomeFit fit) => part switch
    {
        Row row => row with { Parts = [.. row.Parts.Select((p, i) => Keep(p, row.Tracks[i], boxes, fit))] },
        Pile pile => pile with
        {
            Parts = [.. pile.Parts.Select((p, i) => i == pile.Parts.Length - 1 ? Keep(p, wide, boxes, fit)
                : Stretch(Keep(p, wide, boxes, fit), wide, p.Keys.Select(k => boxes[k]).Aggregate((a, b) => a.Union(b)).Height, fit))],
        },
        _ => Given((Block)part, Need(part, wide, fit), wide, fit),
    };

    /// The part asking for `high`, by the last block of its highest column.
    private static HomePart Stretch(HomePart part, double wide, double high, HomeFit fit)
    {
        double now = Need(part, wide, fit);
        if (now > high - Epsilon) return part;
        switch (part)
        {
            case Row row:
                double[] needs = [.. row.Parts.Select((p, i) => Need(p, row.Tracks[i], fit))];
                int most = Array.IndexOf(needs, needs.Max());
                return row with { Parts = row.Parts.SetItem(most, Stretch(row.Parts[most], row.Tracks[most], high, fit)) };
            case Pile pile:
                var last = pile.Parts[^1];
                return pile with { Parts = pile.Parts.SetItem(pile.Parts.Length - 1, Stretch(last, wide, Need(last, wide, fit) + high - now, fit)) };
            default:
                return Given((Block)part, high, wide, fit);
        }
    }
}
