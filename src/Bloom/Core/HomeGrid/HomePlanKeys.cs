using System;
using System.Collections.Generic;
using System.Linq;
using static Bloom.Core.HomePart;
using static Bloom.Core.HomePrecision;

namespace Bloom.Core;

/// The places the arrow keys go through, in their order.
internal static class HomePlanKeys
{
    /// The home to keep after an arrow key; null: there is no further place that way.
    public static HomePlan? Onward(HomeHeld held, HomeSide way)
    {
        if (held.Rest.Root is not { } root) return null;
        var was = held.From.Bounds(held.Keys);
        bool beside = way is HomeSide.Left or HomeSide.Right, on = way is HomeSide.Right or HomeSide.Below;
        List<HomeLanding> places = [];
        if (beside) Across(held.Rest, root, was, places);
        else Down(held.Rest, root, (was.Left + was.Right) / 2, places);
        List<(HomePlan Home, HomeLanding To)> homes = [];
        foreach (var to in places.Select(to => Meant(root, to)))
            if (held.Land(to) is { } next && !(homes.Count > 0 && next.Stands(homes[^1].Home.Boxes))) homes.Add((next, to));
        int here = homes.FindIndex(h => h.Home.Stands(held.From.Boxes));
        double own = was.Start(beside);
        double At((HomePlan Home, HomeLanding) h) => h.Home.Bounds(held.Keys).Start(beside);
        int onward = here >= 0 ? here + (on ? 1 : -1)
            : on ? homes.FindIndex(h => At(h) > own + Epsilon) : homes.FindLastIndex(h => At(h) <= own + Epsilon);
        return onward >= 0 && onward < homes.Count ? held.Let(homes[onward].To) : null;
    }

    /// Along its outline a plate is one block, so there a part inside it stands for the whole plate.
    private static HomeLanding Meant(HomePart root, HomeLanding to)
    {
        var path = root.PathTo(to.Keys)!;
        for (int i = path.Count - 1; i > 0; i--)
        {
            var over = (Line)path[i - 1];
            int at = over.Parts.IndexOf(path[i]);
            if (over is Row == to.Beside && (to.After ? at < over.Parts.Length - 1 : at > 0)) break;
            if (over.Group is not null) to = to with { Keys = [.. over.Keys] };
        }
        return to;
    }

    private static IReadOnlyList<HomePart> Parts<T>(HomePart part) where T : Line => part is T line ? line.Parts : [part];

    /// Down a column at `x`: over a part, then the places inside it, then under it.
    private static void Down(HomePlan plan, HomePart part, double x, List<HomeLanding> places)
    {
        var parts = Parts<Pile>(part);
        for (int i = 0; i < parts.Count; i++)
        {
            places.Add(new(HomeSide.Above, [.. parts[i].Keys]));
            if (parts[i] is Row row) Down(plan, row.Parts.LastOrDefault(c => plan.Bounds(c.Keys).Left <= x) ?? row.Parts[0], x, places);
            else if (parts[i] is Pile) Down(plan, parts[i], x, places);
        }
        places.Add(new(HomeSide.Below, [.. parts[^1].Keys]));
    }

    /// Across a row: a new column before each column, then the place in that column nearest to the height `was` stood at.
    private static void Across(HomePlan plan, HomePart part, HomeBox was, List<HomeLanding> places)
    {
        double y = (was.Top + was.Bottom) / 2;
        var parts = Parts<Row>(part);
        foreach (var column in parts)
        {
            places.Add(new(HomeSide.Left, [.. column.Keys]));
            var band = column is Pile pile ? pile.Parts.LastOrDefault(p => plan.Bounds(p.Keys).Top <= y) ?? pile.Parts[0] : null;
            if (band is Line) Across(plan, band, was, places);
            else if (part is Row)
            {
                var box = plan.Bounds(column.Keys);
                List<HomeLanding> inside = [];
                Down(plan, column, (box.Left + box.Right) / 2, inside);
                // Of two as near the first counts: over a part, not under the one before it.
                places.Add(inside.OrderBy(to => Math.Round(Math.Abs(Edge(to) - was.Top), 3)).First());
            }
        }
        places.Add(new(HomeSide.Right, [.. parts[^1].Keys]));

        double Edge(HomeLanding to) => plan.Bounds(to.Keys) is var box && to.After ? box.Bottom : box.Top;
    }
}
