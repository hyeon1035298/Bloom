using System;
using System.Collections.Generic;
using System.Linq;

namespace Bloom.Core;

/// What is held in a window too narrow for the columns of the home. `held`: the same in the home as it is kept. `seen`: a plan of
/// that home as it stands in this window.
internal sealed class HomeNarrow(HomeHeld held, Func<HomePlan, HomePlan> seen)
{
    private readonly Dictionary<(HomeSide Side, string Keys), HomePlan?> landed = [];

    public HomeHeld Held => held;

    public HomePlan Seen(HomePlan plan) => seen(plan);

    /// The home as it is seen with what is held over or under the blocks `to` names, where the kept home puts it too. There is no
    /// place beside one.
    public HomePlan? Land(HomeLanding to)
    {
        if (to.Beside) return null;
        var place = (to.Side, string.Join('\n', to.Keys.Order(StringComparer.Ordinal)));
        if (!landed.TryGetValue(place, out var home)) landed[place] = home = held.Land(to) is { } next ? seen(next.Settle()) : null;
        return home;
    }
}
