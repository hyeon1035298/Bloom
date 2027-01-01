using System;
using System.Collections.Generic;
using System.Linq;
using static Bloom.Core.HomePart;
using static Bloom.Core.HomePrecision;

namespace Bloom.Core;

/// Where the blocks of a home are drawn. Every block has the height it was given and the last part of a pile takes what is left:
/// a row ends level, there is never a hole, and what stands under a block that leaves comes up.
internal static class HomePlanLayout
{
    /// The highest a hand can make a block, in dip. At the foot of a column it can still get higher.
    public const double Most = HomeSpec.Most * HomeGrid.Module;

    // Two ways to the same width can differ in the last bits, and a block may change its design at just that width.
    private static HomeSpec Spec(Block b, double wide, HomeFit fit) =>
        fit.At(b.Key, Math.Round((wide - b.LeftStrip - b.RightStrip) * fit.Track - HomeGrid.Gap, 6));

    /// The lowest block `b` can be on `wide` tracks.
    private static double Lowest(Block b, double wide, HomeFit fit) => Spec(b, wide, fit).Least * HomeGrid.Module;

    /// The height it comes with there.
    public static double Tall(Block b, double wide, HomeFit fit) => Spec(b, wide, fit).Usual * HomeGrid.Module;

    /// The highest it has a design for there. A hand can make it higher.
    public static double Full(Block b, double wide, HomeFit fit) => Spec(b, wide, fit).Highest * HomeGrid.Module;

    /// The lowest a part can be on `wide` tracks.
    public static double Least(HomePart part, double wide, HomeFit fit) => part switch
    {
        Row row => row.Parts.Select((p, i) => Least(p, row.Tracks[i], fit)).Max(),
        Pile pile => pile.Parts.Sum(p => Least(p, wide, fit)),
        _ => Lowest((Block)part, wide, fit),
    };

    /// Whether only its heading shows there.
    public static bool Closed(Block b, double wide, HomeFit fit) => Spec(b, wide, fit).Closed;

    /// The part with its blocks as they show now. An automatic one of which only the heading shows is as high as that, and has its
    /// height again as soon as it opens.
    public static HomePart Turned(HomePart part, double wide, HomeFit fit) => part switch
    {
        Row row => row with { Parts = [.. row.Parts.Select((p, i) => Turned(p, row.Tracks[i], fit))] },
        Pile pile => pile with { Parts = [.. pile.Parts.Select(p => Turned(p, wide, fit))] },
        _ => Turned((Block)part, wide, fit),
    };

    public static Block Turned(Block b, double wide, HomeFit fit)
    {
        bool closed = Closed(b, wide, fit);
        if (closed == b.Open is not null || closed && b.Own) return b;
        if (closed) return b with { High = Tall(b, wide, fit), Open = b.High };
        double open = b.Open!.Value;
        // One that came with only its heading has no such height yet.
        if (open < Lowest(b, wide, fit) - Epsilon) open = Tall(b, wide, fit);
        return b.Own ? b with { High = Math.Max(b.High, open), Automatic = open, Open = null } : b with { High = open, Open = null };
    }

    /// The fewest tracks a part can have.
    public static double Slim(HomePart part, HomeFit fit) => part switch
    {
        Row row => row.Parts.Sum(p => Slim(p, fit)),
        Pile pile => pile.Parts.Max(p => Slim(p, fit)),
        Block b => fit.Slim(b.Key) + b.LeftStrip + b.RightStrip,
        _ => 0,
    };

    /// The same in whole tracks, which are what the page is saved in.
    public static int Whole(HomePart part, HomeFit fit) => part switch
    {
        Row row => row.Parts.Sum(p => Whole(p, fit)),
        Pile pile => pile.Parts.Max(p => Whole(p, fit)),
        _ => fit.Needs(((Block)part).Key),
    };

    /// The height a part asks for. `pressed`: with its automatic blocks as low as they go.
    public static double Need(HomePart part, double wide, HomeFit fit, bool pressed = false) => part switch
    {
        Row row => row.Parts.Select((p, i) => Need(p, row.Tracks[i], fit, pressed)).Max(),
        Pile pile => pile.Parts.Sum(p => Need(p, wide, fit, pressed)),
        Block { Own: false } b when pressed => Lowest(b, wide, fit),
        _ => Math.Max(((Block)part).High, Lowest((Block)part, wide, fit)),
    };

    /// The boxes of all blocks. `room`: the height of the window, for a home whose automatic blocks give way to it, else 0.
    public static Dictionary<string, HomeBox> Boxes(HomePart root, double room, HomeFit fit)
    {
        Dictionary<string, HomeBox> boxes = [];
        double high = Need(root, HomeGrid.Tracks, fit);
        if (room > 0 && high > room) high = Math.Max(room, Need(root, HomeGrid.Tracks, fit, pressed: true));
        Place(root, new HomeBox(0, 0, HomeGrid.Tracks, high));
        return boxes;

        void Place(HomePart part, HomeBox box)
        {
            if (part is Block block) boxes.Add(block.Key, box);
            else if (part is Row row)
            {
                double x = box.Left;
                for (int i = 0; i < row.Parts.Length; i++) Place(row.Parts[i], box with { Left = x, Right = x += row.Tracks[i] });
            }
            else if (part is Pile pile)
            {
                double y = box.Top;
                double[] heights = Heights(pile, box.Width, box.Height, fit);
                for (int i = 0; i < heights.Length; i++) Place(pile.Parts[i], box with { Top = y, Bottom = y += heights[i] });
            }
        }
    }

    /// `places` as `tree` puts them under and beside each other.
    public static List<HomePlace> Places(HomeTree tree, IReadOnlyList<HomePlace> places, HomeFit fit)
    {
        var flat = HomeCut.Flat(tree, places);
        var byKey = flat.ToDictionary(p => p.Key);
        var root = Turned(HomePlanCut.Parts(tree, key => new Block(key, byKey[key].Given, byKey[key].Own) { Open = byKey[key].Open }), HomeGrid.Tracks, fit);
        var boxes = Boxes(root, 0, fit);
        return flat.ConvertAll(p => p.Drawn(boxes[p.Key], root.Find(p.Key)!));
    }

    private static double[] Heights(Pile pile, double wide, double high, HomeFit fit)
    {
        double[] wish = [.. pile.Parts.Select(p => Need(p, wide, fit))];
        double left = high - wish.Sum();
        if (left < -Epsilon)
        {
            // Only a home that would outgrow its window comes here. Its automatic blocks give the same share of what each can.
            double[] least = [.. pile.Parts.Select(p => Need(p, wide, fit, pressed: true))];
            double can = wish.Sum() - least.Sum();
            if (can > Epsilon)
                for (int i = 0; i < wish.Length; i++) wish[i] -= (wish[i] - least[i]) * Math.Min(1, -left / can);
            return wish;
        }
        wish[^1] += left;
        return wish;
    }
}
