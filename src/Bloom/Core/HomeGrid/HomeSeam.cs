using System;
using System.Collections.Generic;
using System.Linq;

namespace Bloom.Core;

/// The gap between two parts of a home, as long as it runs: `Before` is over it or left of it, `After` under it or right of it.
/// `Line`: where it is, a box with no height or, for an upright one, with no width.
internal sealed record HomeSeam(bool Upright, IReadOnlyList<string> Before, IReadOnlyList<string> After, HomeBox Line)
{
    /// The blocks on one side of it that end there.
    public IEnumerable<string> Along(HomePlan plan, bool before) => (before ? Before : After).Where(k => plan.Boxes[k] is var box
        && Math.Abs(before ? box.End(Upright) - Line.Start(Upright) : box.Start(Upright) - Line.Start(Upright)) < HomePrecision.Epsilon);

    /// Where it is in the same home with other sizes.
    public HomeBox In(HomePlan plan) => plan.Bounds(After) is var box && Upright ? box with { Right = box.Left } : box with { Bottom = box.Top };
}
