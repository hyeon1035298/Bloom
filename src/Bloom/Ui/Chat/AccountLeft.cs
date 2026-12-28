using System;
using System.Collections.Generic;
using System.Linq;
using Bloom.Ai;
using Bloom.Core;

namespace Bloom.Ui;

/// What one AI account has left, as the quick AI's new conversation says it (AccountCells): the home's own words for it,
/// whether the conversation is on it, and whether a click can put it there.
internal sealed record AccountLeft(UsageSays Says, UsagePage Page, bool Chosen, bool Picks)
{
    /// How many stand side by side at most.
    public const int Most = 4;

    /// The accounts of `all` (AiUsage.Accounts) that told their limits, in the home's order. Another PC's are left out: no
    /// conversation here runs on them. Where there are too many, the one the conversation is on and those a click can pick
    /// stay before the others.
    public static List<AccountLeft> Of(List<UsageAccount> all, Func<AiAccount, bool> chosen, Func<AiAccount, bool> picks, DateTime now)
    {
        var told = new List<AccountLeft>();
        foreach (var a in all)
        {
            if (a.OtherPc || AiAccounts.Find(a.Id) is not { } account) continue;
            var says = UsageSays.Of(a, AiUsage.Who(a, all), now);
            if (says.Pages.Count == 0) continue;
            told.Add(new(says, says.Pages.FirstOrDefault(p => p.Group is null) ?? says.Pages[0], chosen(account), picks(account)));
        }
        var kept = told.OrderByDescending(a => a.Chosen).ThenByDescending(a => a.Picks).Take(Most).ToHashSet();
        return told.Where(kept.Contains).ToList();
    }

    /// Whose it is: the account, where the AI's name does not tell it from another one.
    public string Name => Says.Who ?? Says.Name;

    /// "4일 뒤 초기화"; null where it is not known.
    public string? Resets => Page.Main.Until is { } until ? Tr($"{until} 초기화", $"Resets {until.ToLowerInvariant()}") : null;

    /// All it shows: two with the same look alike.
    public string Key => string.Join('\u001f', Says.Key, Chosen, Picks);
}
