using System;
using System.Collections.Generic;
using System.Linq;

namespace Bloom.Core;

/// The changes of the home's tree: a block out of it, into it and moved in it.
internal static class HomeMoves
{
    /// The tree without block `key`; null: it was the only one. What stood beside it takes its tracks, as wide to each other
    /// as before.
    public static HomeTree? Without(HomeTree tree, string key)
    {
        return HomeTree.Tidy(Out(tree));

        HomeTree? Out(HomeTree node)
        {
            if (node is not HomeTree.Group group) return node is HomeTree.Block b && b.Key == key ? null : node;
            List<HomeTree> parts = [];
            List<int> tracks = [];
            for (int i = 0; i < group.Parts.Count; i++)
            {
                if (Out(group.Parts[i]) is not { } part) continue;
                parts.Add(part);
                if (group is HomeTree.Row row) tracks.Add(row.Tracks[i]);
            }
            return parts.Count == 0 ? null : group is HomeTree.Row whole ? new HomeTree.Row(parts, HomeWidths.Share(whole.Tracks.Sum(), tracks)!) : new HomeTree.Pile(parts);
        }
    }

    /// The tree without the blocks `gone` says; null: none is left.
    public static HomeTree? Without(HomeTree? tree, Func<string, bool> gone)
    {
        foreach (string key in tree?.Keys.Where(gone).ToList() ?? [])
            tree = tree is null ? null : Without(tree, key);
        return tree;
    }

    /// The tree with block `key`, which is not in it, where `to` says. Beside others it gets `wide` tracks and they give them
    /// up as wide as they are to each other.
    public static HomeTree Put(HomeTree tree, string key, HomeTarget to, int wide) => Put(tree, new HomeTree.Block(key), to, wide);

    public static HomeTree Put(HomeTree tree, HomeTree block, HomeTarget to, int wide)
    {
        if (to.Side == HomeSide.On) return tree;
        var there = tree.At(to.Path);
        bool before = to.Side is HomeSide.Above or HomeSide.Left;
        var over = to.Path.Length > 0 ? tree.At(to.Path.AsSpan(..^1)) as HomeTree.Row : null;
        if (!to.Upright && over is not null)
        {
            int at = to.Path[^1] + (before ? 0 : 1);
            return HomeTree.Tidy(tree.With(to.Path.AsSpan(..^1), new HomeTree.Row([.. over.Parts.Take(at), block, .. over.Parts.Skip(at)], [.. over.Tracks.Take(at), wide, .. over.Tracks.Skip(at)])))!;
        }
        HomeTree[] both = before ? [block, there] : [there, block];
        if (to.Upright) return HomeTree.Tidy(tree.With(to.Path, new HomeTree.Pile(both)))!;
        int all = over?.Tracks[to.Path[^1]] ?? HomeGrid.Tracks, own = Math.Min(wide, all / 2);
        return HomeTree.Tidy(tree.With(to.Path, new HomeTree.Row(both, before ? [own, all - own] : [all - own, own])))!;
    }

    /// Two blocks in each other's place.
    public static HomeTree Swap(HomeTree tree, string one, string other) =>
        tree.With(tree.PathTo(one)!, new HomeTree.Block(other)).With(tree.PathTo(other)!, new HomeTree.Block(one));

    /// The tree with block `held` moved to `to`, `wide` its tracks beside others; null: something would have less room than it
    /// needs. Over or under another block of the row it stands in by itself the two change places: its own would stay empty.
    public static HomeTree? Move(HomeTree tree, string held, HomeTarget to, Func<string, int> needs, int wide) =>
        Move(tree, new HomeTree.Block(held), to, needs, wide);

    public static HomeTree? Move(HomeTree tree, HomeTree held, HomeTarget to, Func<string, int> needs, int wide)
    {
        if (to.Side == HomeSide.On) return null;
        if (held is HomeTree.Block one && tree.PathTo(one.Key) is { Length: > 0 } from
            && tree.At(from.AsSpan(..^1)) is HomeTree.Row && tree.At(to.Path) is HomeTree.Block there && to.Upright
            && to.Path.Length >= from.Length && to.Path.AsSpan(..(from.Length - 1)).SequenceEqual(from.AsSpan(..^1)))
            return HomeWidths.Settle(Swap(tree, one.Key, there.Key), needs);
        const string mark = "\0"; // in first, then out: the paths stay what they were meanwhile
        var inserted = Put(tree, mark, to, wide);
        var moved = held is HomeTree.Block b ? Without(inserted, b.Key)! : Without(inserted, held.Keys.ToHashSet().Contains)!;
        moved = moved.With(moved.PathTo(mark)!, held);
        return HomeWidths.Settle(held is HomeTree.Block ? moved : HomeTree.Tidy(moved)!, needs);
    }
}
