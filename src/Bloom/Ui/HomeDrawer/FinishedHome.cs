using System.Collections.Generic;
using System.Linq;
using Bloom.Ai;
using Bloom.Core;

namespace Bloom.Ui;

/// A home put together beforehand, picked whole in 홈 편집's drawer: how many columns there are, where they part (`Cuts`,
/// null: evenly), and the blocks that are on, in their order.
internal sealed record FinishedHome(string Id, string Name, int Columns, double[]? Cuts, FinishedBlock[] Blocks)
{

    /// The ids of the user's own homes, which the drawer shows before these: the one the editing found, and the one that a
    /// finished home took the place of before (PreviousHome).
    public const string Now = "now", Previous = "previous";

    /// The key that stands in `Blocks` for the parts the user has on the home (Home.IsPart), in their order. A home without
    /// it has none of them.
    public const string Parts = "parts";

    /// Its lists and cards have no rows and no height set, whatever the user has set for them: they take the room there is.
    public bool TakesRoom { get; init; }

    public static FinishedHome[] All =>
    [
        new("tasks", Tr("할 일 먼저", "Tasks first"), 3, [429d / 1240, 847d / 1240],
        [
            new("aiwork", 0, 2), new("notes", 0), new("t3projects", 1),
            .. Down(2, "usage", "player", Parts, LabHomeBlocks.Lab),
            new(TokenViews.Summary, 0, 2, Period: nameof(TokenPeriod.Month)), new(TokenViews.Chart, 0, 2, Period: nameof(TokenPeriod.Month)), new(TokenViews.Models, 0, 2, Period: nameof(TokenPeriod.Month)),
            new(Home.FavoritesKey, 0, Home.MaxColumns), new(Home.MostUsedKey, 0, Home.MaxColumns),
        ]) { TakesRoom = true },
        new("ai", Tr("AI 작업", "AI work"), 2, null,
        [
            new("usage", 0, Home.MaxColumns),
            .. Down(0, "tokens", "tokenchart", "tokenmodels", "t3projects"),
            .. Down(1, "aiwork", "threads", "notes"),
        ]),
        new("plans", Tr("일정과 메모", "Schedule and notes"), 2, [0.54],
        [
            new("week", 0, Home.MaxColumns),
            .. Down(0, "timers", "recentfiles", "boards", "clipboard"),
            .. Down(1, "notes", "favorites", "player", Home.SystemKey),
        ]),
        new("quiet", Tr("조용하게", "Calm"), 3, null, [.. Down(1, "clock", "favorites", "player", "clipboard")]),
        new("office", Tr("사무용", "Office"), 2, null,
        [
            new("week", 0, Home.MaxColumns),
            .. Down(0, "recentfiles", "clipboard", "commands"),
            .. Down(1, "notes", "timers", "boards", Home.SystemKey),
            new(Home.FavoritesKey, 0, Home.MaxColumns),
        ]),
        new("all", Tr("모두", "Everything"), 3, null,
        [
            .. Down(0, "aiwork", "t3projects", "threads", "usage", "tokens", "tokenchart", "tokenmodels"),
            .. Down(1, "week", "timers", "notes", "boards", "recentfiles", "clipboard"),
            .. Down(2, "player", Home.SystemKey, Parts, LabHomeBlocks.Lab, "commands"),
            new(Home.FavoritesKey, 0, Home.MaxColumns), new(Home.MostUsedKey, 0, Home.MaxColumns),
        ]),
    ];

    /// The blocks `keys` one under another in column `column`.
    private static IEnumerable<FinishedBlock> Down(int column, params string[] keys) => keys.Select(k => new FinishedBlock(k, column));

    /// This home for the user of `now`: its blocks on, but for those of a feature switched off, and every other one off, the
    /// parts gone from it where the home has no place for them. What a block keeps besides its place and its size (its rows,
    /// its period, whether it is folded) stays as it is where the home does not set it.
    public HomeState Of(HomeState now)
    {
        var rest = now.Blocks.ConvertAll(w => w.Copy());
        var on = new List<HomeWidget>();
        void Put(HomeWidget w, FinishedBlock at)
        {
            rest.Remove(w);
            (w.In, w.Shown) = (null, false);
            (w.X, w.W, w.H, w.Own, w.Group, w.Separate) = (0, 0, 0, false, null, false);
            (w.On, w.Column, w.Span, w.Height, w.Apart) = (true, at.Column, at.Span > 1 ? at.Span : null, at.Height, null);
            if (at.Period is { } period) w.Period = period;
            if (TakesRoom) w.Count = null;
            on.Add(w);
        }
        foreach (var b in Blocks)
        {
            if (b.Key == Parts)
                foreach (var part in rest.FindAll(w => w.On && Home.IsPart(w.Key))) Put(part, b);
            else if (Features.Shows(b.Key) && rest.Find(w => w.Identity == b.Key) is { } w) Put(w, b);
        }
        rest.RemoveAll(w => Home.IsPart(w.Key));
        foreach (var w in rest)
        {
            (w.On, w.In, w.Shown) = (false, null, false);
            (w.X, w.W, w.H, w.Own, w.Group) = (0, 0, 0, false, null);
        }
        return new HomeState([.. on, .. rest], Columns, Columns == 2 && Cuts is [var cut] ? cut : 0.5, Columns == 3 ? Cuts : null);
    }

    /// Whether `home` is one of these with its blocks where it puts them now, of the features that are on.
    public static bool Is(HomeState home)
    {
        string arranged = Arranged(home);
        return All.Any(h => Arranged(h.Of(home)) == arranged);
    }

    /// The columns of `home` and where the blocks that are on stand in them, how wide and how high. The rest that can be set
    /// on a home (its rows, its periods, what is folded, where the columns part) does not make it another: so small a change
    /// to a finished home does not take the place of the user's own as 쓰던 홈.
    public static string Arranged(HomeState home) => home.Columns + " " + Home.As(home, () => Home.Arrangement(on: true));
}
