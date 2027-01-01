using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace Bloom.Core;

/// What a press between the blocks takes: the gaps that meet there, or the edges of one block. `Start`: the home as it is, cut so
/// that these gaps are in it. `Own`: the block, or the blocks of a plate, whose edges they are; empty for gaps, which belong to
/// both sides. `Foot`: the block whose lower edge goes by itself.
internal sealed record HomeGrip(HomePlan Start, IReadOnlyList<HomeSeam> Level, IReadOnlyList<HomeSeam> Upright, IReadOnlyList<string> Own, string? Foot = null)
{
    public bool Down => Level.Count > 0 || Foot is not null;
    public bool Across => Upright.Count > 0;

    /// It is the left edge of what it belongs to.
    public bool Leading => Own.Count > 0 && Across && Upright[0].After.Contains(Own[0]);

    public IEnumerable<HomeSeam> Seams => Level.Concat(Upright);

    /// The blocks along it, whose sizes change first.
    public IReadOnlySet<string> Near => field ??= Own.Count > 0 ? Own.ToHashSet()
        : Seams.SelectMany(s => s.Along(Start, before: true).Concat(s.Along(Start, before: false))).ToHashSet();

    public bool Same(HomeGrip? other) => other is not null && Start == other.Start && Foot == other.Foot
        && Own.SequenceEqual(other.Own) && Seams.SequenceEqual(other.Seams);

    /// The blocks whose size is told while it is pulled, each at the corner that moves: what it belongs to, or the two on both
    /// sides of it at `p`, of a crossing two that lie across from each other.
    public IReadOnlyList<(IReadOnlyList<string> Keys, bool Left, bool Top)> Told(Point p)
    {
        if (Own.Count > 0) return [(Own, Leading, false)];
        const double off = .01;
        var seam = Seams.First();
        Point before = seam.Upright ? new(seam.Line.Left - off, p.Y) : new(p.X, seam.Line.Top - off);
        Point after = seam.Upright ? new(seam.Line.Left + off, p.Y) : new(p.X, seam.Line.Top + off);
        if (Down && Across)
        {
            var at = new Point(Upright[0].Line.Left, Level[0].Line.Top);
            (before, after) = (at - new Vector(off, off), at + new Vector(off, off));
        }
        List<(IReadOnlyList<string>, bool, bool)> told = [];
        if (Start.At(before) is { } one) told.Add(([one], false, false));
        if (Start.At(after) is { } other) told.Add(([other], Across, Down));
        return told;
    }
}
