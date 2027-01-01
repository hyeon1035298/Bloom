using System.Collections.Generic;

namespace Bloom.Core;

/// A block or a plate in the hand: the `Part` itself, the plan `From` which it was taken and the `Rest` of that. `Size`: as it was
/// drawn there. `Old`: its old place, as told by the parts on both sides of it. `Row`: the blocks it stood side by side with.
internal sealed record HomeHeld(IReadOnlyList<string> Keys, HomePart Part, HomePlan From, HomePlan Rest, HomeSize Size,
    IReadOnlyList<HomeLanding> Old, IReadOnlyList<string>? Row)
{
    /// Set in a window too narrow for the columns of the home, where all the rest is what is seen there.
    public HomeNarrow? Narrow { get; init; }

    /// The plate it is on with just one other block, `With`. Beside that, over or under it, it still is.
    public (string Plate, string With)? Pair { get; init; }

    /// It comes into the home only now.
    public bool New { get; init; }

    /// The same in the home as it is kept.
    public HomeHeld Whole => Narrow?.Held ?? this;
}
