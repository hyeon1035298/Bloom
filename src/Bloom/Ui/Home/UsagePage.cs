using System;
using System.Collections.Generic;
using System.Linq;
using Bloom.Ai;

namespace Bloom.Ui;

/// One to three limits that stand on an account's card together: the one its large figure is about, and the others. What
/// a card says of them, in which order and with which warning, is told here for every style; the styles only draw it.
internal sealed class UsagePage
{
    private UsagePage(string? group, IReadOnlyList<UsageSay> limits, UsageSay main, string counted) =>
        (Group, Limits, Main, Counted) = (group, limits, main, counted);

    /// The models these are the limits of, which then name the card; null: the account's own.
    public string? Group { get; }

    /// All of them, in the account's order.
    public IReadOnlyList<UsageSay> Limits { get; }

    /// The one the large figure is about: the longest of the account's own. A model's own week is not it even where it is
    /// as long.
    public UsageSay Main { get; }

    /// What the large figure counts: "주간 남음", "주간 사용".
    public string Counted { get; }

    public IEnumerable<UsageSay> Others => Limits.Where(l => !ReferenceEquals(l, Main));

    /// When there is room for one other limit, choose by what is left even when the numbers show usage.
    public UsageSay? Tightest => Others.MinBy(l => l.Left);

    public static UsagePage Of(string? group, IReadOnlyList<UsageLimit> limits, bool left, DateTime now)
    {
        var says = limits.Select(l => UsageSay.Of(l, group, left, now)).ToList();
        var own = limits.Where(l => l.Model is null).ToList();
        var longest = (own.Count > 0 ? own : limits).OrderBy(l => l.WindowMins ?? 0).Last();
        var main = says[limits.TakeWhile(l => !ReferenceEquals(l, longest)).Count()];
        return new(group, says, main, SideUsage.Counted(main.Label, left));
    }

    /// Groups an account's limits into card pages only when a secondary model group has multiple limits (or more than
    /// three limits total), keeping single-line secondary limits like Claude's model week on one 3-line card.
    public static List<(string? Group, List<UsageLimit> Limits)> Split(List<UsageLimit> limits)
    {
        var primary = limits.Where(l => l.Model is null).ToList();
        var groups = new List<(string Model, List<UsageLimit> Limits)>();
        var byModel = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var l in limits)
        {
            if (l.Model is not { Length: > 0 } model) continue;
            if (!byModel.TryGetValue(model, out int idx))
            {
                idx = groups.Count;
                byModel[model] = idx;
                groups.Add((model, new List<UsageLimit>()));
            }
            groups[idx].Limits.Add(l);
        }
        if (groups.Count == 0 || (groups.All(g => g.Limits.Count < 2) && limits.Count <= 3))
            return limits.Count == 0 ? [] : [(null, limits.Take(3).ToList())];

        var pages = new List<(string? Group, List<UsageLimit> Limits)>(1 + groups.Count);
        if (primary.Count > 0) pages.Add((null, primary.Take(2).ToList()));
        foreach (var (model, list) in groups) pages.Add((model, list.Take(2).ToList()));
        return pages;
    }
}
