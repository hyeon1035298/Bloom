using System;
using System.Collections.Generic;
using System.Linq;

namespace Bloom.Core;

/// The home as it hangs together: a block, blocks one under another, or blocks side by side, each of these made of the same
/// again. Laid out like this a home has no hole, whatever is in it. It is cut from the kept list (HomeCut), changed by an
/// edit (HomeMoves) and written back into the list. Never changed itself. A place in it is a path: which of the parts, from
/// the whole home down.
internal abstract class HomeTree
{
    public sealed class Block(string key) : HomeTree
    {
        public string Key => key;
    }

    public abstract class Group(IReadOnlyList<HomeTree> parts) : HomeTree
    {
        public IReadOnlyList<HomeTree> Parts => parts;
    }

    /// One under another, all as wide as each other.
    public sealed class Pile(IReadOnlyList<HomeTree> parts) : Group(parts);

    /// Side by side, all as high as each other; `tracks`: how wide each is.
    public sealed class Row(IReadOnlyList<HomeTree> parts, IReadOnlyList<int> tracks) : Group(parts)
    {
        public IReadOnlyList<int> Tracks => tracks;
    }

    /// The blocks in it, in the order of the kept list.
    public IEnumerable<string> Keys => this switch
    {
        Block b => [b.Key],
        Group g => g.Parts.SelectMany(p => p.Keys),
        _ => [],
    };

    /// The place of block `key`; null: it is not here.
    public int[]? PathTo(string key)
    {
        if (this is Block b) return b.Key == key ? [] : null;
        if (this is Group g)
            for (int i = 0; i < g.Parts.Count; i++)
                if (g.Parts[i].PathTo(key) is { } rest) return [i, .. rest];
        return null;
    }

    /// The place of the part with just the blocks `keys`; null: they stand in no part by themselves.
    public int[]? PathTo(HashSet<string> keys)
    {
        List<int> path = [];
        for (var node = this; ;)
        {
            if (keys.SetEquals(node.Keys)) return [.. path];
            if (node is not Group group) return null;
            int next = Enumerable.Range(0, group.Parts.Count).FirstOrDefault(i => keys.IsSubsetOf(group.Parts[i].Keys), -1);
            if (next < 0) return null;
            path.Add(next);
            node = group.Parts[next];
        }
    }

    public HomeTree At(ReadOnlySpan<int> path)
    {
        var node = this;
        foreach (int i in path) node = ((Group)node).Parts[i];
        return node;
    }

    /// The same with `there` at `path`; not tidied.
    public HomeTree With(ReadOnlySpan<int> path, HomeTree there)
    {
        if (path.IsEmpty) return there;
        var group = (Group)this;
        HomeTree[] parts = [.. group.Parts];
        parts[path[0]] = parts[path[0]].With(path[1..], there);
        return group is Row row ? new Row(parts, row.Tracks) : new Pile(parts);
    }

    /// No pile in a pile, no row in a row, none of a single part; null: nothing is left. A null part is one taken out.
    public static HomeTree? Tidy(HomeTree? node)
    {
        if (node is not Group group) return node;
        List<HomeTree> parts = [];
        List<int> tracks = [];
        for (int i = 0; i < group.Parts.Count; i++)
        {
            if (Tidy(group.Parts[i]) is not { } part) continue;
            if (part is Group inner && inner.GetType() == group.GetType())
            {
                parts.AddRange(inner.Parts);
                if (group is Row over && inner is Row own) tracks.AddRange(HomeWidths.Share(over.Tracks[i], own.Tracks) ?? own.Tracks);
                continue;
            }
            parts.Add(part);
            if (group is Row row) tracks.Add(row.Tracks[i]);
        }
        return parts.Count switch
        {
            0 => null,
            1 => parts[0],
            _ => group is Row ? new Row(parts, tracks) : new Pile(parts),
        };
    }
}
