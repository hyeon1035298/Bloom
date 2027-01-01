using System;
using System.Globalization;
using Bloom.Ai;
using Bloom.Core;

namespace Bloom.Ui;

/// One limit as every usage card says it: its name, the share its figure tells, 0 to 1 (used, or what is left, as the user
/// has it shown), and when it fills up again, null where that is not known. `Left` is how much of it there is still and `Level`
/// how near its end it is, whatever the figure tells.
internal sealed record UsageSay(string Label, double Share, double Left, Fullness Level, string? Until, string Tip)
{
    /// As good as gone: every card marks it.
    public bool NearlyGone => Level == Fullness.Full;

    /// The figure, in whole percent.
    public string Percent => Whole(Share * 100);

    /// The name where it stands beside the account's own limit, which is as long: a model's own week goes by the model.
    public string Short { get; private init; } = Label;

    /// "4일 뒤 초기화": Until in a sentence.
    public string? Resets => Until is { } until ? Tr($"{until} 초기화", $"resets {char.ToLowerInvariant(until[0]) + until[1..]}") : null;

    /// `group`: the models the card is about, whose limits are named by their length alone. `left`: the figure tells what
    /// is left.
    public static UsageSay Of(UsageLimit l, string? group, bool left, DateTime now) =>
        new(Name(l, group), Shown(l.Percent, left) / 100, Shown(l.Percent, true) / 100, GaugeLimits.OfUsage(l.Percent), l.Resets is { } r ? TimerWords.Away(r - now) : null, TipOf(l, left))
        {
            Short = group is null && l.Model is { Length: > 0 } model ? model : Name(l, group),
        };

    private static string Name(UsageLimit l, string? group) =>
        group is null ? l.Title
        : l.WindowMins == UsageLimit.SessionMins ? Tr("5시간", "5-hour")
        : l.WindowMins == UsageLimit.WeekMins ? Tr("주간", "Weekly")
        : l.Title;

    /// The limit's line in the card's tooltip: the percent and the reset.
    private static string TipOf(UsageLimit l, bool left)
    {
        double shown = Shown(l.Percent, left);
        string line = left ? Tr($"{l.Title} {shown:0}% 남음", $"{l.Title} {shown:0}% left") : Tr($"{l.Title} {shown:0}% 사용", $"{l.Title} {shown:0}% used");
        return l.Resets is { } r ? line + Tr($", {r:M/d HH:mm} 초기화", $", resets {r:M/d HH:mm}") : line;
    }

    /// The whole percent a card shows: used, or what's left (the two always add up to 100).
    private static double Shown(double used, bool left) => left ? Math.Max(0, 100 - Math.Round(used)) : Math.Round(used);

    private static string Whole(double percent) => percent.ToString("0", CultureInfo.InvariantCulture);
}
