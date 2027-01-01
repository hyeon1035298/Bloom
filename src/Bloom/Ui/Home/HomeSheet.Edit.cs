using System;
using System.Collections.Generic;
using System.Linq;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// The home of a sheet as it is edited.
internal sealed partial class HomeSheet
{
    /// Parts of a block that is drawn, with nothing to show themselves, by the name of that: they have its place.
    private readonly Dictionary<string, string> sharing = [];

    /// The home as it is edited: all of it as it is kept, in as many columns as that has.
    public HomePlan Plan => field ??= HomePlan.Of(Active, Folded ? Fit.Editing(Active) : Fit, edited);

    /// The home as it stands in this window. In a narrow one its columns are one under another, and each block has the height it
    /// was given.
    public HomePlan Seen => field ??= Folded ? HomePlan.Of(Shown, Fit) : Plan;

    /// `next` as a change of all of the home. What was made of the home as it is seen has the tracks of this window, which are narrower
    /// where it is folded: its heights go to the blocks by name, and the columns stay.
    public HomePlan Whole(HomePlan next) => (next.Fit.Track == Plan.Fit.Track ? next : Plan.Taking(Seen, next)).Settle();

    /// What the blocks can be with `section` on the home as block `key`.
    public HomeFit With(string key, Section section) => Plan.Fit with
    {
        At = (id, wide) => id == key ? HomeBlockView.SpecOf(section, wide) : Fit.At(id, wide),
    };

    /// All faces get one line of names, even when a block on its own would have no heading.
    public HomeFit Stacked(string over, string under, Section? tile) => Plan.Fit with
    {
        At = (key, wide) => key != under ? Fit.At(key, wide) :
            HomeBlockView.Stack(HomeBlockView.SpecOf(blocks[under], wide, true), HomeBlockView.SpecOf(tile ?? blocks[over], wide, true)),
    };

    /// The blocks `keys` in the hand; null: they are not to be seen together in this window.
    public HomeHeld? Lift(IReadOnlyList<string> keys) => InWindow(HomePlanMoves.Lift(Plan, keys));

    /// Block `key` in the hand, which gets a place of its own only now. `from`: the home without it. `fit`: what the blocks can be
    /// with it.
    public HomeHeld Fresh(string key, HomePlan from, HomeFit fit) => InWindow(HomePlanMoves.Fresh(from.For(fit), key, fit.Usual(key)))!;

    /// The home with block `key` where a new one comes. `fit`: what the blocks can be with it.
    public HomePlan? Add(string key, HomePlan to, HomeFit fit) => HomePlanMoves.Add(to.For(fit), key, fit.Usual(key))?.Settle();

    private HomeHeld? InWindow(HomeHeld? whole)
    {
        if (!Folded || whole is null) return whole;
        var from = whole.From == Plan ? Seen : In(whole.From);
        return (whole.New ? HomePlanMoves.Fresh(from, whole.Keys[0], whole.Size) : HomePlanMoves.Lift(from, whole.Keys)) is not { } seen ? null
            : seen with { Rest = whole.New ? from : In(whole.Rest), Narrow = new HomeNarrow(whole, In) };

        HomePlan In(HomePlan plan) => plan.Narrow(plan.Fit with { Track = Fit.Track });
    }

    /// Whether two blocks have just one place: parts that are drawn as one, or faces of a stack.
    private static bool OnePlace(string one, string other) => Home.Of(one) is { } a && Home.Of(other) is { } b && (a.X, a.W, a.H) == (b.X, b.W, b.H)
        && (a.In is null ? b.In is null && HomeJoin.Together(one, other) : a.In == b.In);

    /// Block `key` with those that have its place, in their order; null: it has that alone.
    private List<string>? With(string key) => !sharing.ContainsValue(key) ? null
        : [.. Home.Order().Select(w => w.Identity).Where(k => k == key || sharing.GetValueOrDefault(k) == key)];

    /// The blocks on the page that have nothing to show.
    private IEnumerable<string> Away => Page.Places.Select(p => p.Key).Where(k => !blocks.ContainsKey(k) && !sharing.ContainsKey(k) && Home.Of(k) is { On: true });

    /// The home with those that have nothing to show, as the page has it.
    private HomePlan All => HomePlan.Of(sharing.Count == 0 ? Page : Page with { Places = [.. Page.Places.Where(p => !sharing.ContainsKey(p.Key))] }, Plan.Fit);

    /// The home of an edit kept, with what the page cannot hold of it for the steps after it. A block with nothing to show keeps a
    /// place beside its old neighbour.
    public void Keep(HomePlan plan, string? separate = null)
    {
        plan = Whole(plan);
        string[] away = [.. Away.Where(k => plan.Root?.Find(k) is null)];
        Write((away.Length == 0 ? plan : HomePlanAway.Back(plan, All, away)).Page, separate: separate);
        if (away.Length > 0) Lend(plan.Page);
        if (!Home.Trial) HomeHistory.Plan = plan.Kept;
    }

    /// The places the blocks have for as long as the others of the page have nothing to show.
    private static void Lend(HomePage page)
    {
        foreach (var w in Home.Order()) HomePrecision.Lend(w, null);
        for (int i = 0; i < page.Places.Count; i++)
            foreach (var w in HomeLayers.Of(page.Places[i].Key)) HomePrecision.Lend(w, page.Places[i], i);
        Home.Save();
    }

    /// What the blocks show can change while the home is edited. One with nothing to show any more leaves it as by hand, one that has
    /// something again comes back to its place, and one that shows only its heading now, or all of it again, changes no other.
    /// `before`: the sheet until now. True: that is kept, and a sheet has to be made of it.
    public bool Follow(HomeSheet? before)
    {
        if (!Live || Reserved || Home.Trial || HomeHistory.Start is null) return false;
        if (HomeHistory.Plan is not { Root: { } root } kept || before?.Window != Window) return Stay(Plan);
        List<string> gone = [];
        HashSet<string> came = [.. blocks.Keys];
        foreach (string key in root.Keys)
            if (!came.Remove(key))
            {
                if (came.FirstOrDefault(k => Faces(k).Contains(key) || OnePlace(k, key)) is not { } name) gone.Add(key);
                else
                {
                    came.Remove(name);
                    kept = kept.Renamed(key, name);
                }
            }
        if (came.Count > 0 && !Away.Any()) return Stay(Plan);
        var next = came.Count > 0 ? HomePlanMoves.Without(All, [.. Away]) : gone.Count > 0 ? HomePlanMoves.Without(kept.For(Plan.Fit), gone) : kept.For(Plan.Fit);
        if (next.Stands(Plan.Boxes)) return came.Count + gone.Count > 0 && Stay(next);
        if (!next.Holds()) return Stay(Plan);
        HomeHistory.Adopt(() =>
        {
            if (came.Count + gone.Count > 0) Lend(next.Page);
            else Keep(next.Settle());
        });
        return !Stay(next);

        static bool Stay(HomePlan plan)
        {
            HomeHistory.Plan = plan.Kept;
            return false;
        }
    }
}
