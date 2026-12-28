using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace Bloom.Core;

/// Where a tree and all of its parts stand, in dip from the upper left corner of the home's first block.
internal sealed record HomeFrame(HomeTree Node, Rect Box, IReadOnlyList<HomeFrame> Parts)
{
    /// Of a home laid out as `places`, `track` from the start of one track to the next (HomeGrid.Track).
    public static HomeFrame Of(HomeTree tree, IReadOnlyList<HomePlace> places, double track) => Of(tree, places.ToDictionary(p => p.Key, p => p.H), 0, 0, HomeGrid.Tracks, track);

    private static HomeFrame Of(HomeTree node, Dictionary<string, int> heights, double x, double y, int tracks, double track)
    {
        double wide = HomeGrid.Wide(tracks, track);
        if (node is not HomeTree.Group group) return new HomeFrame(node, new Rect(x, y, wide, HomeGrid.High(heights[((HomeTree.Block)node).Key])), []);
        List<HomeFrame> parts = [];
        double left = x, top = y;
        for (int i = 0; i < group.Parts.Count; i++)
        {
            int own = group is HomeTree.Row row ? row.Tracks[i] : tracks;
            parts.Add(Of(group.Parts[i], heights, left, top, own, track));
            if (group is HomeTree.Row) left += own * track;
            else top = parts[^1].Box.Bottom + HomeGrid.Gap;
        }
        return new HomeFrame(node, new Rect(x, y, wide, (group is HomeTree.Row ? parts.Max(p => p.Box.Bottom) : top - HomeGrid.Gap) - y), parts);
    }

    public HomeFrame At(int[] path)
    {
        var frame = this;
        foreach (int i in path) frame = frame.Parts[i];
        return frame;
    }

    /// The blocks in it with their paths, its own being `path`.
    public IEnumerable<(HomeFrame Frame, int[] Path)> Blocks(int[] path) =>
        Node is HomeTree.Block ? [(this, path)] : Parts.SelectMany((p, i) => p.Blocks([.. path, i]));

    /// The box of block `key`; empty: it is not here.
    public Rect BoxOf(string key) => Node.PathTo(key) is { } path ? At(path).Box : Rect.Empty;
}
