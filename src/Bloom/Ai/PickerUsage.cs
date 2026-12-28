using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Bloom.Core;

namespace Bloom.Ai;

/// What is left of the plan behind each AI the model picker lists: the same limit the account's own chip and the taskbar
/// show (UsageExport.BarLimit). An AI Bloom has no number for (an API key, omp, an instance T3 reports nothing of) has
/// none here either.
internal static class PickerUsage
{
    /// Bloom's own side of the AI `kind`: the account the conversation goes on with there.
    public static double? OfBloom(ChatThread thread, string kind) =>
        kind is "claude" or "chatgpt" ? ChatSides.Usage(ChatSides.AccountOf(thread, kind).Id)?.Left : null;

    /// T3's instances on this PC, by their id: the number of the Bloom account signed in with the same e-mail, else what
    /// T3 itself last read. The files are read away from the caller's thread, the accounts on it.
    public static async Task<Dictionary<string, double>> OfT3() => (await T3Sides()).ToDictionary(x => x.Key, x => x.Value.Left, StringComparer.Ordinal);

    /// The same instances with what else is known of each: the limit's name, when it starts again and the plan.
    public static async Task<Dictionary<string, SideUsage>> T3Sides()
    {
        var instances = await Task.Run(T3Usage.Read);
        var sides = new Dictionary<string, SideUsage>(StringComparer.Ordinal);
        foreach (var i in instances.Where(i => i.Linked is null && !i.Unavailable && i.Limits.Count > 0))
        {
            if (ChatSides.Usage(AccountOf(i)?.Id) is { } known) sides[i.Id] = known;
            else
            {
                var card = new UsageAccount(i.Kind, i.Plan, i.Limits, i.Checked);
                if (UsageExport.BarLimit(card, new AiAccount()) is { } limit) sides[i.Id] = SideUsage.Of(limit, card);
            }
        }
        return sides;
    }

    /// The T3 instance on this PC each of Bloom's accounts is signed in on too, by the account's id. It is who runs a
    /// conversation, not a usage number, so it is known with 'T3에서 사용량 받기' off too. An instance taken out of T3
    /// leaves its file behind: of two with one e-mail the one T3 looked at last counts.
    public static async Task<Dictionary<string, string>> T3Instances()
    {
        var found = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!Settings.Current.T3Link) return found;
        foreach (var i in (await Task.Run(T3Usage.Instances)).Where(i => i.Linked is null).OrderByDescending(i => i.Checked))
            if (AccountOf(i) is { } mine) found.TryAdd(mine.Id, i.Id);
        return found;
    }

    /// Bloom's account signed in with the instance's e-mail.
    private static AiAccount? AccountOf(T3UsageInstance i) =>
        i.Email is null ? null : AiAccounts.All.Find(a => a.Kind == i.Kind && string.Equals(a.Email?.Trim(), i.Email, StringComparison.OrdinalIgnoreCase));
}
