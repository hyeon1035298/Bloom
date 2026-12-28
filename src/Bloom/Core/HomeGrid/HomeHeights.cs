using System;
using System.Collections.Generic;
using System.Linq;

namespace Bloom.Core;

/// What it costs the home, and every part of it, to be 1 to `most` modules high: a block's price rises with the square of
/// the way from the height it had, so a change is shared out evenly, and an empty module costs more the more stands under
/// it. Side by side the prices of a height are added up, as all are as high as each other; one under another the cheapest
/// way to share the height is taken. A chosen height is then handed down the same way.
internal sealed class HomeHeights
{
    /// The price of a module more or less than a height set by hand while the home is edited, and when only the window's
    /// height changes (then it stays as good as always).
    public const double Own = 20, OwnKept = 1000;

    private readonly Dictionary<string, HomePlace> places;
    private readonly HomeFit fit;
    private readonly IReadOnlySet<string>? still;
    private readonly double own;
    private readonly HomeTree root;
    private readonly Dictionary<HomeTree, double[]> tables = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<HomeTree, List<int[]>> shares = new(ReferenceEqualityComparer.Instance); // for each part of a pile but the first, its height by the height of all up to it

    /// `still`: the blocks that keep their height whatever it costs.
    public HomeHeights(HomeTree root, IEnumerable<HomePlace> places, HomeFit fit, int most, IReadOnlySet<string>? still = null, double own = Own)
    {
        (this.root, this.fit, this.still, this.own) = (root, fit, still, own);
        this.places = places.ToDictionary(p => p.Key);
        Most = Math.Max(most, Least(root));
        Table(root, 0);
    }

    /// The modules `node` needs.
    private int Least(HomeTree node) => node switch
    {
        HomeTree.Row row => row.Parts.Max(Least),
        HomeTree.Pile pile => pile.Parts.Sum(Least),
        HomeTree.Block block when places[block.Key] is var p => Math.Max(fit.Spec(p.Key, p.W).Least, still?.Contains(p.Key) == true ? p.H : 0),
        _ => 1,
    };

    public int Most { get; }

    /// What the home costs at `height`; infinite: it can't be.
    public double At(int height) => height > 0 && height <= Most ? tables[root][height] : double.PositiveInfinity;

    private double Price(HomePlace p, HomeSpec s, int height, int under)
    {
        if (height < s.Least || height != p.H && still?.Contains(p.Key) == true) return double.PositiveInfinity;
        return Cost(p, s, height, under, own);
    }

    private static double Cost(HomePlace p, HomeSpec s, int height, int under, double own)
    {
        double way = height - p.H, air = s.Air(height);
        return ((p.Own ? own : s.Stiff) * way * way + s.Empty * air * air * (1 + under / 2.0)) * p.W / HomeGrid.Tracks;
    }

    /// The same price for an exact edit, where both the widths and the heights are already known.
    public static double Change(HomePage before, HomePage after, HomeFit fit)
    {
        return Sum(after.Tree!, 0);

        double Sum(HomeTree node, int under)
        {
            if (node is HomeTree.Block b)
            {
                var p = after[b.Key]!.Value;
                return Cost(p with { H = before[b.Key]!.Value.H }, fit.Spec(b.Key, p.W), p.H, under, Own);
            }
            var parts = ((HomeTree.Group)node).Parts;
            double total = 0;
            for (int i = 0; i < parts.Count; i++)
                total += Sum(parts[i], under + (node is HomeTree.Pile ? parts.Count - i - 1 : 0));
            return total;
        }
    }

    /// `under`: how many parts stand under this one in its pile.
    private double[] Table(HomeTree node, int under)
    {
        var table = new double[Most + 1];
        table[0] = double.PositiveInfinity;
        switch (node)
        {
            case HomeTree.Block block:
                var place = places[block.Key];
                var spec = fit.Spec(place.Key, place.W);
                for (int h = 1; h <= Most; h++) table[h] = Price(place, spec, h, under);
                break;
            case HomeTree.Row row:
                foreach (var part in row.Parts)
                {
                    double[] of = Table(part, under);
                    for (int h = 1; h <= Most; h++) table[h] += of[h];
                }
                break;
            case HomeTree.Pile pile:
                List<int[]> picks = [];
                table = Table(pile.Parts[0], under + pile.Parts.Count - 1);
                for (int i = 1; i < pile.Parts.Count; i++)
                {
                    double[] of = Table(pile.Parts[i], under + pile.Parts.Count - 1 - i), both = new double[Most + 1];
                    var pick = new int[Most + 1];
                    Array.Fill(both, double.PositiveInfinity);
                    for (int all = 2; all <= Most; all++)
                        for (int h = 1; h < all; h++)
                            if (table[all - h] + of[h] < both[all] - 1e-9) (both[all], pick[all]) = (table[all - h] + of[h], h);
                    picks.Add(pick);
                    table = both;
                }
                shares[node] = picks;
                break;
        }
        return tables[node] = table;
    }

    /// The height of every block in a home `height` high.
    public Dictionary<string, int> Give(int height)
    {
        Dictionary<string, int> got = [];
        Give(root, height, got);
        return got;
    }

    private void Give(HomeTree node, int height, Dictionary<string, int> got)
    {
        switch (node)
        {
            case HomeTree.Block block:
                got[block.Key] = height;
                break;
            case HomeTree.Row row:
                foreach (var part in row.Parts) Give(part, height, got);
                break;
            case HomeTree.Pile pile:
                var picks = shares[node];
                for (int i = pile.Parts.Count - 1; i > 0; i--)
                {
                    int h = picks[i - 1][height];
                    Give(pile.Parts[i], h, got);
                    height -= h;
                }
                Give(pile.Parts[0], height, got);
                break;
        }
    }
}
