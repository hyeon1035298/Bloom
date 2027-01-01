using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using static Bloom.Core.HomePart;
using static Bloom.Core.HomePlanLayout;
using static Bloom.Core.HomePlanShape;
using static Bloom.Core.HomePrecision;

namespace Bloom.Core;

/// Blocks taken out of a home and put into it. Everything is worked out from the plan the hand took them from, never from the
/// last one it was shown.
internal static class HomePlanMoves
{
    /// The most of its old row that a block takes when it comes back to it.
    private const double Back = .75;

    /// The plan without the blocks `keys`: those under them come up, and columns beside them share their tracks.
    public static HomePlan Without(HomePlan plan, IReadOnlyCollection<string> keys)
    {
        var rest = Out(plan.Root);
        return plan.With(rest is null ? null : Fit(rest, HomeGrid.Tracks, plan.Fit) ?? rest).Settle();

        HomePart? Out(HomePart? part) => part is Line line ? Tidy(line, [.. line.Parts.Select(Out)])
            : part is Block block && keys.Contains(block.Key) ? null : part;
    }

    /// The part that is just the blocks `keys` in the hand; null: they stand in no part by themselves.
    public static HomeHeld? Lift(HomePlan plan, IReadOnlyList<string> keys)
    {
        if (plan.Root?.PathTo(keys) is not { } path) return null;
        var box = plan.Bounds(keys);
        var over = path.Count > 1 ? path[^2] : null;
        var part = path[^1] is Block b
            ? b with { Before = b.Before ?? new HomeSize(box.Width, b.Given), Automatic = null, LeftStrip = 0, RightStrip = 0 } : path[^1];
        return new HomeHeld(keys, part, plan, Without(plan, keys), new HomeSize(box.Width, box.Height), Origin(over as Line, path[^1]),
            over is Row row ? [.. row.Keys.Except(keys)] : null)
        {
            Pair = over is Line { Group: { } plate, Parts: [Block one, Block other] } ? (plate, keys.Contains(one.Key) ? other.Key : one.Key) : null,
        };
    }

    /// A block that is not in the home yet in the hand. It gets the height it usually has in the place where it lands.
    public static HomeHeld Fresh(HomePlan plan, string key, HomeSize usual) =>
        new([key], Turned(new Block(key, usual.Height, false) { Before = usual }, usual.Width, plan.Fit), plan, plan, usual, [], null) { New = true };

    private static List<HomeLanding> Origin(Line? over, HomePart part)
    {
        List<HomeLanding> old = [];
        if (over is null) return old;
        int at = over.Parts.IndexOf(part);
        if (at > 0) old.Add(new(over is Pile ? HomeSide.Below : HomeSide.Right, [.. over.Parts[at - 1].Keys]));
        if (at < over.Parts.Length - 1) old.Add(new(over is Pile ? HomeSide.Above : HomeSide.Left, [.. over.Parts[at + 1].Keys]));
        return old;
    }

    /// The plan with what is held at `to`. Beside something it gets at most as high as that is, so that the home does not grow.
    /// Null: there is no room for it there.
    public static HomePlan? Land(this HomeHeld held, HomeLanding to)
    {
        if (held.Old.Any(to.Same)) return held.From;
        if (held.Narrow is { } narrow) return narrow.Land(to);
        var (rest, fit) = (held.Rest, held.Rest.Fit);
        if (rest.Root is not { } root) return rest.With(held.Part);
        if (Put(root, HomeGrid.Tracks, held, to, fit) is not { } put || Fit(Outer(Tidy(put)!), HomeGrid.Tracks, fit) is not { } fits) return null;
        double most = to.Beside ? rest.Bounds(to.Keys).Height : double.PositiveInfinity;
        return Kept(rest.With(fits.Change(held.Keys, Laid)));

        HomePart Laid(HomePart laid, double wide)
        {
            var free = laid is not Block block ? laid : held.New ? block with { High = Tall(block, wide, fit) } : In(block, wide, fit);
            if (Need(free, wide, fit) <= most + Epsilon) return free;
            var lower = HomePlanLines.Sized(free, wide, Math.Max(most, Least(free, wide, fit)), foot: true, fit);
            return laid is Block own && lower is Block now ? now with { Before = own.Before, Own = own.Own } : lower;
        }
    }

    /// The home to keep when what is held is let go at `to`; null: in its old place.
    public static HomePlan Let(this HomeHeld held, HomeLanding? to) => to is { } there ? held.Whole.Land(there)!.Settle() : held.Whole.From;

    /// A page has to hold it, on as many whole tracks as its blocks need.
    private static HomePlan? Kept(HomePlan plan) => plan.Holds() ? plan : null;

    /// A block that was held, in a place `wide` tracks across. It keeps its height, but in a wider place it gets as much lower as
    /// it gets wider: otherwise the home would grow with every move.
    private static Block In(Block b, double wide, HomeFit fit)
    {
        if (b.Before is not { } own) return b;
        if (wide <= own.Width + Epsilon) return High(own.Height);
        // Half a row goes up, whatever the last bits of the widths are: twice as wide is the usual case.
        double same = Math.Floor(own.Width * own.Height / wide / HomeGrid.Module + .5 + Epsilon) * HomeGrid.Module;
        return High(Math.Max(Least(b, wide, fit), Math.Min(own.Height, same)));

        Block High(double high) => b.Own || b.Open is null ? b with { High = high } : b with { High = Tall(b, wide, fit), Open = high };
    }

    /// The part with what is held at one side of the part `to` names, which can also be some neighbours of a pile or a row. Over
    /// and under them it is as wide as they are together. Beside them it gets an even share of the tracks and not more than its
    /// own width, and in the row it came from the width it had there. Null: there is no such part here.
    private static HomePart? Put(HomePart part, double wide, HomeHeld held, HomeLanding to, HomeFit fit)
    {
        string? pair = held.Pair is { } two && to.Keys is [var only] && only == two.With ? two.Plate : null;
        if (part.Is(to.Keys)) return pair is null ? Join(part, wide) : (Line)Join(part, wide) with { Group = pair };
        if (part is not Line line) return null;
        int first = -1, last = -1;
        for (int i = 0; i < line.Parts.Length; i++)
            if (line.Parts[i].Keys.Any(to.Keys.Contains)) (first, last) = (first < 0 ? i : first, i);
        if (first < 0) return null;
        int end = last + 1;
        double tracks = line is Row on ? on.Tracks[first..end].Sum() : wide;
        if (first == last && (pair is not null || !line.Parts[first].Is(to.Keys)))
            return Put(line.Parts[first], tracks, held, to, fit) is { } inner ? line with { Parts = line.Parts.SetItem(first, inner) } : null;
        HomePart run = first == last ? line.Parts[first] : line is Row row
            ? new Row(row.Parts[first..end], row.Tracks[first..end]) : new Pile(line.Parts[first..end]);
        if (!run.Is(to.Keys)) return null;
        if (line is Row == to.Beside) return Into(line, to.After ? end : first, wide);
        ImmutableArray<HomePart> parts = [.. line.Parts[..first], Join(run, tracks), .. line.Parts[end..]];
        return line is Row old ? old with { Parts = parts, Tracks = [.. old.Tracks[..first], tracks, .. old.Tracks[end..]] } : line with { Parts = parts };

        HomePart Join(HomePart there, double across)
        {
            if (there is Line { Group: null } own && own is Row == to.Beside) return Into(own, to.After ? own.Parts.Length : 0, across);
            return to.Beside ? Into(new Row([there], [across]), to.After ? 1 : 0, across) : new Pile(to.After ? [there, held.Part] : [held.Part, there]);
        }

        HomePart Into(Line own, int at, double across)
        {
            var with = own.Parts.Insert(at, held.Part);
            if (own is not Row beside) return own with { Parts = with };
            double mine = held.Row is { } came && beside.Is(came) ? Math.Min(held.Size.Width, across * Back)
                : Math.Min(held.Part is Block { Before: { } before } ? before.Width : held.Size.Width, across / with.Length);
            double[] wish = [.. beside.Tracks.Select(t => t * (across - mine) / across).ToImmutableArray().Insert(at, mine)];
            return beside with { Parts = with, Tracks = [.. Share(wish, [.. with.Select(p => Slim(p, fit))], across) ?? wish] };
        }
    }

    /// Two blocks in each other's place. The size belongs to the place. Null: one of them does not fit there.
    public static HomePlan? Swap(HomePlan plan, string one, string other)
    {
        var tree = Turned(plan.Root!.Map(b => b.Key == one || b.Key == other
            ? b with { Key = b.Key == one ? other : one, High = b.Given, Open = null, Before = null, LeftStrip = 0, RightStrip = 0 } : b), HomeGrid.Tracks, plan.Fit);
        return Fit(tree, HomeGrid.Tracks, plan.Fit) is { } fits ? Kept(plan.With(fits)) : null;
    }

    /// What is held in the place of block `key`, on top of it. `stacked`: what the blocks can be with the two in one place.
    /// Null: they do not fit there.
    public static HomePlan? Stack(this HomeHeld held, string key, HomeFit stacked)
    {
        var rest = held.Rest.For(stacked);
        if (held.Part is not Block || rest.Root is not { } root || root.Find(key) is null) return null;
        return Fit(root, HomeGrid.Tracks, stacked) is { } fits ? Kept(rest.With(fits)) : null;
    }

    /// The block `shown` of the stack `key` in a place of its own right under it. The `left` ones stay, by the name of the first.
    /// `apart`: what the blocks can be then.
    public static HomePlan? Unstack(HomePlan plan, string key, string shown, IReadOnlyList<string> left, HomeSize usual, HomeFit apart)
    {
        var rest = plan.With(plan.Root!.Map(b => b.Key != key ? b : left.Count > 1 ? b with { Key = left[0] } : new Block(left[0], b.High, b.Own))).For(apart);
        return (Fresh(rest, shown, usual) with { Size = usual with { Width = HomeGrid.Tracks } }).Land(new(HomeSide.Below, [left[0]]));
    }

    /// A new block under the column that ends first, if that is wide enough for it; of two alike under the one nearer to its
    /// `usual` width. Where there is no such column it goes under everything.
    public static HomePlan? Add(HomePlan plan, string key, HomeSize usual)
    {
        var held = Fresh(plan, key, usual);
        if (plan.Root is not { } root) return plan.With(held.Part);
        if ((root is Pile pile ? pile.Parts : [root]).LastOrDefault(p => p is Row) is Row row)
        {
            var columns = row.Parts.Select((p, i) => (Part: p, Wide: row.Tracks[i], High: Need(p, row.Tracks[i], plan.Fit)))
                .Where(c => c.Wide >= Slim(held.Part, plan.Fit) - Epsilon).OrderBy(c => Math.Round(c.High, 3)).ThenBy(c => Math.Abs(c.Wide - usual.Width));
            foreach (var column in columns)
                if (held.Land(new(HomeSide.Below, [.. column.Part.Keys])) is { } next) return next;
        }
        return held.Land(new(HomeSide.Below, [.. root.Keys]));
    }
}
