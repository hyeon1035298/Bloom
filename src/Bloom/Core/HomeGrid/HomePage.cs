using System;
using System.Collections.Generic;
using System.Linq;

namespace Bloom.Core;

/// The home as it is kept: its blocks in their order with their places, and `Room`, the modules there were for it when it
/// was last changed. A home that filled its window then fills it at another height too; a shorter one stays as it is, and a
/// longer one as much longer. `Wide`: the tracks of the window it takes, in the middle of it; its blocks count their own
/// twelve on them.
internal sealed record HomePage(IReadOnlyList<HomePlace> Places, int Room, int Wide = HomeGrid.Tracks)
{
    /// The price of a module past the window, and of one less than the home should be high: a list then gets some rows of
    /// room, and a home of two short lists ends before the window does.
    private const double Over = 60, Short = 16;

    public HomePlace? this[string key] => Places.Where(p => p.Key == key).Cast<HomePlace?>().FirstOrDefault();

    public HomeTree? Tree => HomeCut.Tree(Places);

    /// The modules it is high.
    public int High => HomeCut.High(Places);

    public bool Same(HomePage other) => Room == other.Room && Wide == other.Wide && Places.SequenceEqual(other.Places);

    /// On import and removing a block, share out the window's height by the prices In has. The home is laid down with what it
    /// shows at that moment, so a list with little in it must not hold the blocks beside it to its few rows.
    public HomePage Fill(HomeFit fit, HomeTree? shown = null)
    {
        if ((shown ?? Tree) is not { } tree) return this;
        var flat = HomeCut.Flat(tree, Places);
        var heights = new HomeHeights(tree, flat, fit, fit.Room, Kept(flat));
        int best = Cheapest(heights, h => h > fit.Room ? Over * (h - fit.Room) : Short * (fit.Room - h), fit.Room);
        // Two hand sizes may not end together. Keep both and let In find a compromise for display only.
        return this with { Places = double.IsFinite(heights.At(best)) ? With(flat, heights.Give(best)) : flat, Room = fit.Room };
    }

    /// The home's blocks in the window `fit` tells of, nothing changed where nothing has to be. `shown`: the tree to show,
    /// where it is another than the kept one's (HomeFit.Of, blocks with nothing to show left out).
    public List<HomePlace> In(HomeFit fit, HomeTree? shown = null)
    {
        if ((shown ?? Tree) is not { } tree) return [];
        var places = HomeCut.Flat(tree, Places);
        int now = fit.Room, kept = HomeCut.High(places), all = High;
        int wish = all >= Room ? now : Math.Min(kept, now), end = now + (kept == all ? Math.Max(0, all - Room) : 0);
        int most = Math.Max(Math.Max(kept, now), Room) + 16;
        var fixedHeights = Kept(places);
        var heights = new HomeHeights(tree, places, fit, most, fixedHeights, HomeHeights.OwnKept);
        double More(int h) => (h > end ? Over * (h - end) : 0) + (h < wish ? Short * (wish - h) : 0);
        int best = Cheapest(heights, More, kept);
        // A fold or a new minimum can make two kept heights incompatible. Show the nearest fit without changing storage.
        if (fixedHeights is not null && !double.IsFinite(heights.At(best)))
        {
            heights = new HomeHeights(tree, places, fit, most, own: HomeHeights.OwnKept);
            best = Cheapest(heights, More, kept);
        }
        // it doesn't fit whatever is done, so it scrolls: as it was then, nothing pressed together for it
        if (best > end && kept > end && double.IsFinite(heights.At(kept))) best = Cheapest(heights, _ => 0, kept);
        return With(places, heights.Give(best));
    }

    private static List<HomePlace> With(List<HomePlace> places, Dictionary<string, int> heights) => places.ConvertAll(p => p with { H = heights[p.Key] });

    private static HashSet<string>? Kept(List<HomePlace> places)
    {
        HashSet<string>? kept = null;
        foreach (var p in places)
            if (p.Own) (kept ??= []).Add(p.Key);
        return kept;
    }

    /// The height of the least price, `more` added to it; of two alike the one nearer to `kept`.
    private static int Cheapest(HomeHeights heights, Func<int, double> more, int kept)
    {
        int best = heights.Most;
        double least = double.PositiveInfinity;
        for (int h = 1; h <= heights.Most; h++)
        {
            double price = heights.At(h) + more(h);
            if (double.IsPositiveInfinity(price) || price > least + 1e-9 || price > least - 1e-9 && Math.Abs(h - kept) >= Math.Abs(best - kept)) continue;
            (best, least) = (h, price);
        }
        return best;
    }

    /// The home as it is kept from now on: laid out again and again until nothing moves, so that it opens next time as it
    /// is seen now. `shown`: as for In, the first time.
    public HomePage Rest(HomeFit fit, HomeTree? shown = null)
    {
        var places = In(fit, shown);
        for (int i = 0; i < 8; i++)
        {
            var next = (this with { Places = places, Room = fit.Room }).In(fit);
            if (next.SequenceEqual(places)) break;
            places = next;
        }
        return this with { Places = places, Room = fit.Room };
    }

    /// The home after an edit; null: it can't be. As After below, its blocks as they are.
    public HomePage? After(HomeTree? tree, HomeFit fit) => After(tree, fit, Places, null, false, out _);

    /// The home after an edit: hung together as `tree`, its blocks otherwise as in `places`. It stays as high as it was where
    /// it can (`level`: it has to). `still`: the blocks whose height the edit leaves alone, or set itself, while an edge is
    /// held; the home then stands as the hand has it and is laid to rest (Rest) once it is let go. `price`: what it changed,
    /// by which two edits compare. Null: it can't be.
    public HomePage? After(HomeTree? tree, HomeFit fit, IReadOnlyList<HomePlace> places, IReadOnlySet<string>? still, bool level, out double price)
    {
        price = 0;
        if (tree is null) return this with { Places = [], Room = fit.Room };
        var flat = HomeCut.Flat(tree, places);
        int was = High, room = Math.Max(fit.Room, was);
        var fixedHeights = Kept(flat);
        if (fixedHeights is not null && still is not null) fixedHeights.UnionWith(still);
        var heights = new HomeHeights(tree, flat, fit, room + 24, fixedHeights ?? still);
        double More(int h) => (h > room ? Over * (h - room) : 0) + (h < was ? Short * (was - h) : 0);
        int best = level ? was : Cheapest(heights, More, was);
        price = heights.At(best) + More(best);
        if (!double.IsFinite(price)) return null;
        var next = this with { Places = With(flat, heights.Give(best)), Room = fit.Room };
        return still is null ? next.Rest(fit) : next;
    }
}
