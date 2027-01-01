using System;
using System.Collections.Generic;
using System.Linq;
using static Bloom.Core.HomePart;

namespace Bloom.Core;

/// Plates put together by hand: a part of the home with a name.
internal static class HomePlanGroups
{
    /// The blocks `keys` on one plate named `id`; nothing moves. A plate that loses a block to it is none any more. Null: together they
    /// are no rectangle, or a home with it needs more whole tracks than a page has or a height no hand can give.
    public static HomePlan? Group(HomePlan plan, IReadOnlyCollection<string> keys, string id)
    {
        if (keys.Count < 2) return null;
        var bare = Off(plan.Root!, p => p.Keys.Any(keys.Contains));
        // Its blocks need not have been one part of the home until now: columns beside each other can go on past the plate. No line
        // parts it from a block that lies in its corner.
        return HomePlanCut.Of([.. bare.Blocks], [.. HomePlanCut.Plates(bare), (id, [.. keys])], plan.Boxes, plan.Room, plan) is { } next
            && HomePlanLayout.Whole(next.Root!, plan.Fit) <= HomeGrid.Tracks
            && next.Root!.Blocks.All(b => b.High <= HomePlanLayout.Most + HomePrecision.Epsilon) ? next : null;
    }

    public static HomePlan Ungroup(HomePlan plan, string id) => plan.With(HomePlanShape.Tidy(Off(plan.Root!, p => p.Group == id))).Settle();

    /// The part without the names of the plates `which` says.
    private static HomePart Off(HomePart part, Func<HomePart, bool> which) => part is not Line line ? part
        : line with { Group = line.Group is not null && which(line) ? null : line.Group, Parts = [.. line.Parts.Select(p => Off(p, which))] };
}
