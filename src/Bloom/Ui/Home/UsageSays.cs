using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Bloom.Ai;
using Bloom.Core;

namespace Bloom.Ui;

/// What one AI account's card on the home says, in every style and at every height: whose it is, its limits (UsagePage), or
/// what stands in their place (signed out, an API key's balance). It is the account and the settings in words, with no look
/// of its own.
internal sealed class UsageSays
{
    /// Numbers older than this are drawn faded, with their age: the last tries to read them failed.
    private static readonly TimeSpan Fresh = TimeSpan.FromMinutes(15);

    /// The page each account's card was left on (its own limits, or a model group's).
    private static readonly Dictionary<string, int> Turned = [];

    /// The user's own words for the account, or its AI's name.
    public required string Name { get; init; }

    /// Whose account it is, where its name does not tell it from another of its kind.
    public string? Who { get; init; }

    public string? Plan { get; init; }

    /// How old numbers are that are old; another PC's account whose T3 sent nothing for a day says that it needs a refresh.
    public string? Age { get; init; }

    public string? AgeTip { get; init; }

    /// The numbers are old ones, whether or not that is said: they are drawn faded.
    public bool Stale { get; init; }

    /// The account, where the last look at it gave nothing: its card has the way back instead of its limits.
    public AiAccount? SignedOut { get; init; }

    public UsageBalance? Balance { get; init; }

    public required IReadOnlyList<UsagePage> Pages { get; init; }

    /// The whole card's tooltip: its name and plan, whose it is, and every limit.
    public required string Tip { get; init; }

    /// The AI's kind (claude, chatgpt, gemini), its logo's file and the letter that stands for one.
    public string? Kind { get; init; }

    public string? Logo { get; init; }

    public required string Letter { get; init; }

    public required string Id { get; init; }

    /// The user can give it another place and a name of their own.
    public bool Own { get; init; }

    /// The page shown, and the limits on it (null: it has none).
    public int At { get; private set; }

    public UsagePage? Page => At < Pages.Count ? Pages[At] : null;

    /// What stands where the name does: a page of a model group is named by it.
    public string Title => Page?.Group ?? Name;

    /// `who`: AiUsage.Who.
    public static UsageSays Of(UsageAccount a, string? who, DateTime now)
    {
        var account = AiAccounts.Find(a.Id);
        string? alias = account?.Alias is { Length: > 0 } words ? words : null;
        if (alias is not null) who = null; // the user's own words name it
        string name = alias ?? a.Name;
        string? kind = account?.Kind ?? a.Kind;
        bool failed = account is not null && AiUsage.Failed(a.Id), left = Settings.Current.UsageLeft;
        var pages = failed || a.Balance is not null ? [] : UsagePage.Split(a.Limits).ConvertAll(p => UsagePage.Of(p.Group, p.Limits, left, now));
        bool needs = T3OtherPc.NeedsRefresh(a, now), stale = now - a.Fetched > Fresh;
        string at = a.Fetched.ToString("g", CultureInfo.CurrentCulture);
        return new()
        {
            Id = a.Id,
            Own = HomeViews.Named(a),
            Name = name,
            Who = who,
            Plan = a.Plan is { Length: > 0 } ? a.Plan : null,
            Age = needs ? Tr("갱신 필요", "Needs refresh") : stale ? App.Engine.Ago(a.Fetched) : null,
            AgeTip = needs ? Tr($"{at}에 받았습니다. 양쪽 PC에서 T3가 켜져 있으면 업데이트됩니다.", $"Received {at}. Updates while T3 runs on both PCs") : Tr("마지막으로 받은 때", "Last updated"),
            Stale = stale,
            SignedOut = failed ? account : null,
            Balance = failed ? null : a.Balance,
            Pages = pages,
            Tip = a.Balance?.Tip ?? string.Join("\n", new[] { string.Join(" ", new[] { name, a.Plan }.Where(x => x is { Length: > 0 })), who, failed ? UsageParts.OutWords : null }.OfType<string>().Concat(a.Limits.Select(l => UsageSay.Of(l, null, left, now).Tip))),
            Kind = kind,
            // another PC's account, and a sample: its kind's company logo (it has no AiAccount, so no logo of the user's)
            Logo = account is not null ? UsageIcons.Shown(account) : a.Kind is { } other ? OfficialLogos.For(other) : null,
            Letter = UsageLogo.Letter(a.Name, kind),
            At = Turned.TryGetValue(a.Id, out int kept) && kept > 0 && kept < pages.Count ? kept : 0,
        };
    }

    /// The next page, or the one before it.
    public void Turn(int by = 1)
    {
        if (Pages.Count < 2) return;
        At = (At + by + Pages.Count) % Pages.Count;
        Turned[Id] = At;
    }

    /// All of it in words: two with the same look alike (Section.WidgetKey).
    public string Key => string.Join('\u001f', new object?[] { Id, Name, Who, Plan, Age, Age is null ? null : AgeTip, Stale, SignedOut?.Id, Balance, Tip, Kind, Logo, At }.Concat(Pages.SelectMany(p => p.Limits.Prepend<object?>(p.Group))));
}
