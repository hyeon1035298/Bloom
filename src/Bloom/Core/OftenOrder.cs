using System;
using System.Collections.Generic;
using System.Linq;

namespace Bloom.Core;

/// The order the home has the most opened apps in (자주 여는 앱), kept with what it is made from (Usage). It is worked out
/// once a day, so an icon is found in the place it was in before, however often another app was opened since.
internal sealed class OftenOrder
{
    /// The day it was worked out on, as Of is told it.
    public string Day { get; set; } = "";

    /// The apps' ids, the most opened first: as many as a home can show at most, then what came after them in the day. A
    /// place whose app was forgotten has none.
    public List<string> Ids { get; set => field = value ?? []; } = []; // a file edited by hand could say null

    /// The order for `day`: `kept` while it is of that day, with more after it once fewer than `shown` of it can be shown
    /// (`can`). `ranked`: all that can be shown, the most opened first; gone through only where some are to be added.
    public static OftenOrder Of(string day, OftenOrder? kept, IReadOnlySet<string> can, IEnumerable<string> ranked, int shown)
    {
        if (kept?.Day != day) return new() { Day = day, Ids = [.. ranked.Take(Home.CountMax)] };
        int lacking = shown - kept.Ids.Count(can.Contains);
        List<string> more = lacking > 0 ? [.. ranked.Except(kept.Ids).Take(lacking)] : [];
        return more.Count == 0 ? kept : new() { Day = day, Ids = [.. kept.Ids, .. more] };
    }

    /// The first `shown` of them for the home. One that can not be shown lends its place to the next of those after them
    /// and has it again once it can; the others stay in theirs.
    public IEnumerable<string> Shown(IReadOnlySet<string> can, int shown)
    {
        var next = new Queue<string>(Ids.Skip(shown).Where(can.Contains));
        foreach (string id in Ids.Take(shown))
            if (can.Contains(id)) yield return id;
            else if (next.TryDequeue(out string? instead)) yield return instead;
    }

    /// `to`, the id `from` has now, in its place; where both have one, in the first of them.
    public void Rekey(string from, string to)
    {
        int at = Ids.IndexOf(from), other = Ids.IndexOf(to);
        if (at < 0) return;
        Ids[at] = "";
        if (other < 0 || at < other) Ids[at] = to;
        if (other > at) Ids[other] = "";
    }

    /// `id` is counted anew from here on: its place goes to the next for good.
    public void Forget(string id)
    {
        int at = Ids.IndexOf(id);
        if (at >= 0) Ids[at] = "";
    }
}
