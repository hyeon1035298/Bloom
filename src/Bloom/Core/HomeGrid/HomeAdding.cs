using System;
using System.Collections.Generic;
using System.Linq;

namespace Bloom.Core;

/// A block that is not on the home yet put on it.
internal static class HomeAdding
{
    /// The price of a track more than a block has use for, against that of what gives way for it (HomePage.After).
    private const double TooWide = 30;

    /// Up to this high the last block across the whole home is its closing line, and a new one goes over it.
    private const int ClosingLine = 4;

    /// Where `to` says, `wide` its tracks beside others (null: those it needs); null: there is no room for it there.
    public static HomePage? At(HomePage page, string key, HomeTarget to, HomeFit fit, int? wide = null) => At(page, key, to, fit, wide, out _);

    private static HomePage? At(HomePage page, string key, HomeTarget to, HomeFit fit, int? wide, out double price)
    {
        price = 0;
        if (to.Side == HomeSide.On) return null;
        if (page.Tree is not { } tree) return Below(page, key, fit).Rest(fit);
        if (HomeWidths.Settle(HomeMoves.Put(tree, key, to, wide ?? fit.Needs(key)), fit.Needs) is not { } with) return null;
        int w = HomeCut.Flat(with, [.. page.Places, new HomePlace(key, 0, 0, 1)]).First(p => p.Key == key).W;
        return page.After(with, fit, [.. page.Places, new HomePlace(key, 0, w, fit.Spec(key, w).Usual)], null, false, out price);
    }

    private static HomePage Below(HomePage page, string key, HomeFit fit) =>
        page with { Places = [.. page.Places, new HomePlace(key, 0, HomeGrid.Tracks, fit.Spec(key, HomeGrid.Tracks).Usual)], Room = fit.Room };

    /// Where the home has the most room for it: under the last block of the column that has to change least for it, or
    /// under them all, over a closing line; not much wider than it has use for.
    public static HomePage Anywhere(HomePage page, string key, HomeFit fit)
    {
        if (page.Tree is not { } tree) return Below(page, key, fit).Rest(fit);
        HomePage? best = null;
        double least = double.PositiveInfinity;
        IEnumerable<HomeTarget> places = Feet(tree, []).Select(path => new HomeTarget(HomeSide.Below, path));
        if (tree is HomeTree.Pile pile && pile.Parts[^1] is HomeTree.Block last && page[last.Key]!.Value.H <= ClosingLine)
            places = places.Prepend(new HomeTarget(HomeSide.Above, [pile.Parts.Count - 1]));
        foreach (var to in places)
        {
            if (At(page, key, to, fit, null, out double price) is not { } with) continue;
            int wide = with[key]!.Value.W;
            price += TooWide * Math.Max(0, wide * page.Wide / (double)HomeGrid.Tracks - fit.Spec(key, wide).Widest);
            if (price >= least - 1e-9) continue;
            (best, least) = (with, price);
        }
        // A folded row can keep hand heights that cannot meet side by side. A new row under it
        // needs none of them to change. Leave the compromise for display to HomePage.In.
        return best ?? Below(page, key, fit);
    }

    /// The last block of every column, and the home as a whole.
    private static IEnumerable<int[]> Feet(HomeTree node, int[] path)
    {
        if (path.Length == 0) yield return path;
        if (node is not HomeTree.Group group) yield break;
        for (int i = 0; i < group.Parts.Count; i++)
        {
            int[] part = [.. path, i];
            if (group.Parts[i] is HomeTree.Block ? group is HomeTree.Row || path.Length > 0 && i == group.Parts.Count - 1 : false) yield return part;
            foreach (int[] foot in Feet(group.Parts[i], part)) yield return foot;
        }
    }

    /// Block `key` in the free place (HomeSizing.Free); null: it is too narrow for it, or there is none.
    public static HomePage? InFree(HomePage page, string key, HomeFit fit)
    {
        if (page.Tree is not { } tree || tree.PathTo(HomeSizing.Free) is not { } path || page[HomeSizing.Free] is not { } free || fit.Needs(key) > free.W) return null;
        return page.After(tree.With(path, new HomeTree.Block(key)), fit, [.. page.Places.Where(p => p.Key != HomeSizing.Free), new HomePlace(key, free.X, free.W, fit.Spec(key, free.W).Usual)], null, false, out _);
    }
}
