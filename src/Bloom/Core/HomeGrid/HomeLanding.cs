using System.Collections.Generic;
using System.Linq;

namespace Bloom.Core;

/// Where what is held lands in a plan: at one side of the part that is just the blocks `Keys`, or on a block in the same place.
internal readonly record struct HomeLanding(HomeSide Side, IReadOnlyList<string> Keys)
{
    public bool Beside => Side is HomeSide.Left or HomeSide.Right;
    public bool After => Side is HomeSide.Right or HomeSide.Below;

    /// It passes its neighbour inside the place it has, so the pointer moves on with it.
    public bool Passing { get; init; }

    public bool Same(HomeLanding other) => Side == other.Side && Keys.Count == other.Keys.Count && Keys.All(other.Keys.Contains);
}
