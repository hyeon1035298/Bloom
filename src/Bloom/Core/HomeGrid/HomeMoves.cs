using System;
using System.Collections.Generic;
using System.Linq;

namespace Bloom.Core;

/// The home's tree without some of its blocks.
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
}
