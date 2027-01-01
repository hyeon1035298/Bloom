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

    /// Kept with the heights its blocks were given (HomePlan). A page of an older version has only those they were drawn with, and is
    /// drawn as that version did until the home is edited.
    public bool Planned { get; init; }

    // A plate can cross the columns that an ordinary cut would solve independently.
    public IReadOnlyDictionary<string, string[]> Plates { get; init; } = new Dictionary<string, string[]>();

    // Independent columns can be visited in any order. Within a track the order determines each top.
    private (IReadOnlyList<HomePlace> Places, int Room)? Mark { get; init; }
    public bool Exact => Mark is { } saved && saved.Room == Room && SamePlaces(saved.Places);
    public HomePage Marked() => this with { Mark = (Places, Room) };
    public HomePage Unmarked() => Mark is null ? this : this with { Mark = null };

    private bool SamePlaces(IReadOnlyList<HomePlace> saved)
    {
        if (ReferenceEquals(Places, saved)) return true;
        if (Places.Count != saved.Count) return false;
        for (int track = 0; track < HomeGrid.Tracks; track++)
        {
            bool Here(HomePlace p) => p.X <= track && track < p.End;
            if (!Places.Where(Here).SequenceEqual(saved.Where(Here))) return false;
        }
        return true;
    }

    public HomeTree? Tree => Plates.Count == 0 || Places.Count == 0 ? HomeCut.Tree(Places, exact: Level)
        : HomeTree.Tidy(HomeGroups.Together(this, Plates.Values));

    /// Its lines lie between rows and still fit together, so it is cut by them. Of places that do not, only the rows can be trusted.
    internal bool Level => Planned && Places.Any(p => p.Remainder != 0) && HomePrecision.Tiles(Places);

    public bool KeepsPlates(HomePage next) =>
        Plates.Values.All(keys => !HomeGroups.Whole(this, keys) || HomeGroups.Whole(next, keys));

    /// The modules it is high.
    public int High => HomeCut.High(Places);

    public bool Same(HomePage other) => Room == other.Room && Wide == other.Wide && Places.SequenceEqual(other.Places);

    public bool SameLayout(HomePage other) => Same(other) && Exact == other.Exact && Planned == other.Planned
        && Plates.Count == other.Plates.Count && Plates.All(p => other.Plates.TryGetValue(p.Key, out var keys) && keys.SequenceEqual(p.Value));

    /// On import and removing a block, share out the window's height by the prices In has. The home is laid down with what it
    /// shows at that moment, so a list with little in it must not hold the blocks beside it to its few rows.
    public HomePage Fill(HomeFit fit, HomeTree? shown = null)
    {
        if ((shown ?? Tree) is not { } tree) return this;
        var flat = HomeCut.Flat(tree, Places);
        HomePrecision.FitWidths(flat, fit);
        var heights = new HomeHeights(tree, flat, fit, fit.Room, Kept(flat));
        int best = Cheapest(heights, h => h > fit.Room ? Over * (h - fit.Room) : Short * (fit.Room - h), fit.Room);
        // Two hand sizes may not end together. Keep both and let In find a compromise for display only.
        var filled = double.IsFinite(heights.At(best)) ? With(flat, heights.Give(best)) : flat;
        return this with { Places = HomePrecision.Checked(filled, fit), Room = fit.Room };
    }

    // An automatic block that was closed or opened since shares the room again without changing what was saved.
    internal bool CanKeepExact(IReadOnlyList<HomePlace> places, HomeFit fit) =>
        places.All(p => p.Own || fit.Spec(p).Closed == (Planned && p.Open is not null));

    /// Whether a block shows only its heading now and did not when the page was kept, or the other way round.
    private bool Turns(HomePlace p, HomeFit fit) => Planned && fit.Spec(p) is { Closed: true } heading ? !p.Own && p.Open is null && p.H > heading.Usual : p.Open is not null;

    /// A block as it shows now: closed it keeps the height it had open, and opened it has that again.
    private HomePlace Turned(HomePlace p, HomeFit fit)
    {
        if (!Turns(p, fit)) return p;
        if (p.Open is null) return p with { Open = p.Given };
        double high = p.Own ? Math.Max(p.Open.Value, p.Given) : p.Open.Value;
        int rows = (int)Math.Floor(high / HomeGrid.Module + .5);
        return p with { H = rows, Remainder = high - rows * HomeGrid.Module, Open = null };
    }

    /// A whole-module adjustment needs a zero-offset mark only if the solver would move it.
    public HomePage AtEdges(HomeFit fit)
    {
        var page = this with { Room = fit.Room, Mark = null };
        if (!HomePrecision.Fits(Places, fit)) return page.Rest(fit);
        if (Places.Any(p => p.Fine)) return page;
        if (!CanKeepExact(Places, fit)) return page.Rest(fit);
        return page.In(fit).Any(p => page[p.Key] != p) ? page.Marked() : page;
    }

    public HomePage View(HomeFit fit, HomeTree? shown) => View(fit, shown, Places);

    private HomePage View(HomeFit fit, HomeTree? shown, IReadOnlyList<HomePlace> from)
    {
        if (shown is null) return this with { Places = [], Room = fit.Room };
        var places = In(fit, shown, from, out bool kept);
        var view = this with { Places = places, Room = fit.Room };
        return kept && Exact ? view.Marked() : view.Unmarked();
    }

    /// The page in a window too narrow for its columns. Each block has the height it was given, and what is lent to one is what the
    /// columns that are still beside its own are longer.
    public HomePage Narrow(HomeFit fit, HomeTree tree)
    {
        var folded = HomeWidths.Fold(tree, fit.Needs);
        return View(fit, folded, Planned ? HomePlanLayout.Places(folded, Places, fit) : Places);
    }

    /// The home's blocks in the window `fit` tells of, nothing changed where nothing has to be. `shown`: the tree to show,
    /// where it is another than the kept one's (HomeFit.Of, blocks with nothing to show left out).
    public List<HomePlace> In(HomeFit fit, HomeTree? shown = null) => In(fit, shown, Places, out _);

    private List<HomePlace> In(HomeFit fit, HomeTree? shown, IReadOnlyList<HomePlace> from, out bool keptEdges)
    {
        keptEdges = false;
        if ((shown ?? Tree) is not { } tree) return [];
        var saved = HomeCut.Flat(tree, from);
        var places = saved.ConvertAll(p => Turned(p, fit));
        HomePrecision.FitWidths(places, fit);
        int now = fit.Room, kept = HomeCut.High(places), all = High;
        // Automatic blocks that gave way to the window for one with nothing to show now have its rows again.
        bool freed = kept < now && saved.Exists(p => !p.Own && p.Given > p.Height + HomeGrid.Gap + HomePrecision.Epsilon);
        // Do not charge a freshly moved seam for a fraction of an empty row. The positions already
        // satisfy the same viewport; pricing whole modules again would move the neighbours on drop.
        if (!freed && Room == now && kept <= all && !saved.Exists(p => Turns(p, fit)) && (places.Exists(p => p.Fine) || Exact && CanKeepExact(saved, fit))
            && HomePrecision.Fits(places, fit))
        {
            keptEdges = true;
            return places;
        }
        int wish = all >= Room ? now : Math.Min(kept, now), end = now + (kept == all ? Math.Max(0, all - Room) : 0);
        int most = Math.Max(Math.Max(kept, now), Room) + 16;
        // The saved page may have been made when accounts occupied several rows. Reflow only
        // the display copy, without moving a hand-sized edge or breaking a fine seam.
        if (!places.Exists(p => p.Fine))
            for (int i = 0; i < places.Count; i++)
                if (places[i] is { Own: false } p && fit.Spec(p) is { CompactBand: true } band && band.Usual < p.H)
                    places[i] = p with { H = band.Usual };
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
        return HomePrecision.Checked(With(places, heights.Give(best)), fit);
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

    /// The home hung together as `tree`, laid to rest as Rest does it. It stays as high as it was where it can. Null: it can't be.
    public HomePage? After(HomeTree? tree, HomeFit fit)
    {
        if (tree is null) return this with { Places = [], Room = fit.Room };
        var flat = HomeCut.Flat(tree, Places);
        HomePrecision.FitWidths(flat, fit);
        int was = High, room = Math.Max(fit.Room, was);
        var heights = new HomeHeights(tree, flat, fit, room + 24, Kept(flat));
        int best = Cheapest(heights, h => (h > room ? Over * (h - room) : 0) + (h < was ? Short * (was - h) : 0), was);
        if (!double.IsFinite(heights.At(best))) return null;
        return (this with { Places = HomePrecision.Checked(With(flat, heights.Give(best)), fit), Room = fit.Room }).Rest(fit);
    }
}
