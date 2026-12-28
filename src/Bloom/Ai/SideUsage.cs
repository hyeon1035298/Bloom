using System;
using Bloom.Core;

namespace Bloom.Ai;

/// What is left of the plan behind an account AI chat runs on: the limit its taskbar shows (its name, "주간"), how much of
/// it is left (0…100), when it starts again, and the plan. Said as the setting has it, left or used.
internal sealed record SideUsage(UsageLimit Main, string? Plan, UsageLimit? Other)
{
    /// At or under this much left it is as good as gone.
    private const double AlmostGone = 10;

    /// A second window on the same account, never a model's own limit. If the taskbar already shows the
    /// five-hour session, the week goes beside it instead.
    public static SideUsage Of(UsageLimit limit, UsageAccount card)
    {
        int mins = limit.WindowMins == UsageLimit.SessionMins ? UsageLimit.WeekMins : UsageLimit.SessionMins;
        return new(limit, card.Plan, card.Limits.Find(l => l.Model is null && l.WindowMins == mins));
    }

    private string Limit => Main.Title;

    public double Left => Math.Clamp(100 - Main.Percent, 0, 100);

    public DateTime? Resets => Main.Resets;

    public bool Low => Left <= AlmostGone;

    /// The percent shown, left or used.
    public double Shown => Settings.Current.UsageLeft ? Left : 100 - Left;

    /// "주간 남음", "주간 사용": what the percent is of, where the number stands by itself.
    public string About => Counted(Limit, Settings.Current.UsageLeft);

    /// What a number tells of the limit named `limit`: how much of it is left, or used.
    public static string Counted(string limit, bool left) => left ? Tr($"{limit} 남음", $"{limit} limit left") : Tr($"{limit} 사용", $"{limit} limit used");

    /// "주간 53% 남음".
    public string Words => Settings.Current.UsageLeft ? Tr($"{Limit} {Shown:0}% 남음", $"{Limit} {Shown:0}% left") : Tr($"{Limit} {Shown:0}% 사용", $"{Limit} {Shown:0}% used");
}
