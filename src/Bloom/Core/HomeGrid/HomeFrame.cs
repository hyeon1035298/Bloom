using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace Bloom.Core;

/// Where a tree and all of its parts stand, in dip from the upper left corner of the home's first block.
internal sealed record HomeFrame(HomeTree Node, Rect Box, IReadOnlyList<HomeFrame> Parts)
{
    /// Of a home laid out as `places`, `track` from the start of one track to the next (HomeGrid.Track).
    public static HomeFrame Of(HomeTree tree, IReadOnlyList<HomePlace> places, double track) => Of(tree, places.ToDictionary(p => p.Key), 0, 0, HomeGrid.Tracks, track);

    private static HomeFrame Of(HomeTree node, Dictionary<string, HomePlace> places, double x, double y, int tracks, double track)
    {
        if (node is not HomeTree.Group group)
        {
            var p = places[((HomeTree.Block)node).Key];
            return new HomeFrame(node, new Rect(x + p.LeftShift * track, y, Math.Max(0, HomeGrid.Wide(tracks, track)
                + (p.RightShift - p.LeftShift) * track), Math.Max(0, p.Height)), []);
        }
        List<HomeFrame> parts = [];
        double left = x, top = y;
        for (int i = 0; i < group.Parts.Count; i++)
        {
            int own = group is HomeTree.Row row ? row.Tracks[i] : tracks;
            parts.Add(Of(group.Parts[i], places, left, top, own, track));
            if (group is HomeTree.Row) left += own * track;
            else top = parts[^1].Box.Bottom + HomeGrid.Gap;
        }
        var bounds = parts[0].Box;
        for (int i = 1; i < parts.Count; i++) bounds.Union(parts[i].Box);
        return new HomeFrame(node, bounds, parts);
    }

    public HomeFrame At(int[] path)
    {
        var frame = this;
        foreach (int i in path) frame = frame.Parts[i];
        return frame;
    }

    /// The blocks in it.
    public IEnumerable<HomeFrame> Blocks => Node is HomeTree.Block ? [this] : Parts.SelectMany(p => p.Blocks);

    /// The box of block `key`; empty: it is not here.
    public Rect BoxOf(string key) => Node.PathTo(key) is { } path ? At(path).Box : Rect.Empty;
}
