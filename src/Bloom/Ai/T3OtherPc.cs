using System;
using System.Collections.Generic;
using System.Linq;
using Bloom.Core;

namespace Bloom.Ai;

/// 다른 PC 계정: the accounts another PC's T3 checked (T3Usage, `caches\linked`) that this PC's Bloom has none of, shown
/// as usage-only cards (no sign-in, rename or move) named by T3's display name. One card per kind and e-mail, the one
/// checked last (a PC T3 lost touch with can keep an old copy beside a newer one). The e-mail only matches: the card
/// carries none (Who stays null). Antigravity has no e-mail, so its card comes only while this PC has no Antigravity
/// card of its own, and then just the one checked last.
internal static class T3OtherPc
{
    /// Older than this, the card says 갱신 필요 where its age was (the other PC's T3 has sent nothing for a day).
    public static readonly TimeSpan RefreshAfter = TimeSpan.FromHours(24);

    /// The card's id: "t3:<environment>:<instance>", never an AiAccount's.
    private const string IdPrefix = "t3:";

    /// The order the cards come in: Claude, ChatGPT, then Antigravity, each by name.
    private static readonly string[] KindOrder = { "claude", "chatgpt", "gemini" };

    /// The other-PC cards from T3's instances (only the linked ones count). `accounts`: every Bloom account, hidden ones
    /// included (a hidden account comes back as no other-PC card); `ownAntigravity`: this PC shows its own Antigravity
    /// card.
    internal static List<UsageAccount> Cards(IReadOnlyList<T3UsageInstance> instances, IEnumerable<AiAccount> accounts, bool ownAntigravity)
    {
        var mine = accounts.Where(a => a.Kind is "claude" or "chatgpt" && a.Email?.Trim() is { Length: > 0 })
            .Select(a => (a.Kind, Email: a.Email!.Trim())).ToList();
        var usable = instances.Where(i => i.Linked is not null && !i.Unavailable && i.Limits.Count > 0).ToList();
        var picked = usable.Where(i => i.Kind is "claude" or "chatgpt" && i.Email is not null)
            .GroupBy(i => (i.Kind, Email: i.Email!.ToUpperInvariant()))
            .Where(g => !mine.Exists(m => m.Kind == g.Key.Kind && string.Equals(m.Email, g.Key.Email, StringComparison.OrdinalIgnoreCase)))
            .Select(g => g.MaxBy(i => i.Checked)!)
            .ToList();
        if (!ownAntigravity && usable.Where(i => i.Kind == "gemini").MaxBy(i => i.Checked) is { } antigravity) picked.Add(antigravity);
        return picked.Select(Card)
            .OrderBy(c => Array.IndexOf(KindOrder, c.Kind)).ThenBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private static UsageAccount Card(T3UsageInstance i) =>
        new(i.DisplayName is { Length: > 0 } name ? name : DefaultName(i.Kind), i.Plan, i.Limits, i.Checked)
        {
            Id = IdPrefix + i.Linked + ":" + i.Id,
            OtherPc = true,
            Kind = i.Kind,
        };

    /// The name T3 gives each kind when the instance has none of its own.
    private static string DefaultName(string kind) => kind switch
    {
        "chatgpt" => "ChatGPT",
        "gemini" => "Antigravity",
        _ => "Claude",
    };

    /// An other-PC card whose numbers are older than RefreshAfter: 갱신 필요 instead of its age.
    internal static bool NeedsRefresh(UsageAccount a, DateTime now) => a.OtherPc && now - a.Fetched > RefreshAfter;
}
