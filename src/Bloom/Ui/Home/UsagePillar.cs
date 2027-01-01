using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace Bloom.Ui;

/// An account beside others with a gauge for each of its limits, all of them alike: one under another, in a lower place beside
/// each other or on a line each. Where none of these fits it is a UsageRail, which has them in words.
internal static class UsagePillar
{
    /// The middle of the line with the name where there is no more room than that takes, where what is under it starts, how
    /// much further down both go where there is, and from the mark to the name.
    private const double First = 9, Under = 24, Lift = 9, Side = 6;

    /// How much further apart than they have to be the limits stand at the most, one under another or on a line each, and how
    /// much further from the name; and those on a line each in the height a block comes with, which a hand can set lower.
    private const double PileMost = 16, LineMost = 10, TopMost = 8, LineUsual = 4;

    /// One of the ways the limits can stand, the same for every account of the block: `Down` of them one under another.
    private readonly record struct Way(int Down, UsageMeters.Columns? Lines)
    {
        /// How high they are, each with when it fills up again or without.
        public double Needs(bool resets) => UsageMeters.Piled(Lines is not null, resets) is var (high, step) ? (Down - 1) * step + high : 0;

        public bool Row => Down == 1;
    }

    /// Where everything stands: the lines with the name and under it, the limits from `Top` on, beside each other (`Row`), on a
    /// line each (`Lines`) or one `Step` under another, how they say when they fill up again, and where the last one ends.
    internal sealed record Plan(double First, double? Second, bool Row, UsageMeters.Columns? Lines, double Top, double Step, UsageMeters.Reset Resets, double Bottom);

    /// The limits on the page of an account that has the most.
    private static int Most(IEnumerable<UsageSays> accounts) => accounts.SelectMany(a => a.Pages).Select(p => p.Limits.Count).DefaultIfEmpty().Max();

    /// How wide a part has to be for the limits of `accounts`.
    public static double Least(IEnumerable<UsageSays> accounts) => accounts.Max(a => UsageMeters.Least(a));

    /// The ways there are for `accounts` in parts `wide` across, the first the best.
    private static List<Way> Ways(IReadOnlyList<UsageSays> accounts, double wide)
    {
        int count = Most(accounts);
        double least = Least(accounts);
        var ways = new List<Way>();
        if (count < 2 || wide < least) return ways;
        ways.Add(new(count, null));
        if (UsageMeters.Wide(count, least) <= wide) ways.Add(new(1, null));
        if (UsageMeters.OnLines(accounts, wide) is { } lines) ways.Add(new(count, lines));
        return ways;
    }

    /// How high a place has to be for a gauge for each limit without pressing them together, and how high one can be used, in
    /// parts `wide` across; 0: these have no room for that.
    public static (double Least, double Most) High(IReadOnlyList<UsageSays> accounts, double wide)
    {
        var ways = Ways(accounts, wide);
        if (ways.Count == 0) return default;
        return (Under + ways.Min(w => w.Needs(false) + (w.Lines is null ? 0 : (w.Down - 1) * LineUsual)), Under + Lift + UsageFace.LineHigh + ways[0].Needs(true));
    }

    /// The plan for `accounts` in parts `wide` across and `high` high, the first in which each limit says when it fills up
    /// again, else the first there is room for; null: there is none for a gauge each.
    public static Plan? For(IReadOnlyList<UsageFace> accounts, double wide, double high)
    {
        bool unclear = accounts.Any(f => f.Unclear);
        List<UsageSays> says = [.. accounts.Select(f => f.Says)];
        var plans = Ways(says, wide).Select(w => In(w, high, unclear, UsageMeters.Said(says, wide, w.Row))).OfType<Plan>().ToList();
        return plans.Find(p => p.Resets != UsageMeters.Reset.None) ?? plans.FirstOrDefault();
    }

    private static Plan? In(Way way, double high, bool unclear, UsageMeters.Reset said)
    {
        double spare = high - Under - way.Needs(false), more = way.Needs(true) - way.Needs(false);
        if (spare < 0) return null;
        // what there is room for beside them, the first first: whose account each is, when each limit fills up again (where that
        // does not press a pile together), the name on the first line of the blocks beside this one, and what is left parts them
        double told = unclear && spare >= UsageFace.LineHigh ? UsageFace.LineHigh : 0;
        spare -= told;
        bool resets = said != UsageMeters.Reset.None && (way.Lines is { } columns ? columns.End > 0 : spare >= more + (way.Row ? 0 : Lift));
        if (resets) spare -= more;
        double lift = Math.Min(Lift, spare), apart = (spare - lift) / way.Down;
        double top = Math.Round(Under + told + lift + Math.Min(TopMost, apart));
        var (one, step) = UsageMeters.Piled(way.Lines is not null, resets);
        step += Math.Min(way.Lines is null ? PileMost : LineMost, apart);
        return new(First + lift, told > 0 ? First + lift + UsageFace.LineHigh : null, way.Row, way.Lines, top, step, resets ? said : UsageMeters.Reset.None,
            top + (way.Down - 1) * step + one);
    }

    public static Placed Draw(UsageFace f, double wide, double high, Plan plan)
    {
        var on = new Placed(wide, high);
        double from = UsageFace.MarkSize + Side, room = wide - from;
        on.Put(f.Mark(), 0, plan.First - UsageFace.MarkSize / 2, UsageFace.MarkSize, UsageFace.MarkSize);
        var name = f.RailName(room, out _);
        name.Measure(new Size(room, high));
        on.Line(name, from, plan.First, room);
        on.Tag = new UsageCard.ToolLine(Math.Min(wide, from + name.DesiredSize.Width + Side), wide, plan.First);
        if (plan.Second is { } second && f.UnderName(room) is { } told) on.Line(told, 0, second, wide);
        if (f.Says.Page is not { } page)
        {
            // an amount of money with its word under it, or the way back in
            double middle = plan.Top + UsageFace.LineHigh / 2 + (f.Says.SignedOut is null ? 0 : 4);
            on.Line(f.RailValue(UsageMeters.Small, wide), 0, middle, wide);
            if (f.Instead(wide) is { } words) on.Line(words, 0, middle + UsageFace.LineHigh, wide);
        }
        else if (plan.Row) UsageMeters.Row(on, f, page.Limits, 0, plan.Top, wide, plan.Resets);
        else UsageMeters.Pile(on, f, page.Limits, plan.Top, plan.Step, wide, plan.Lines, plan.Resets);
        return on;
    }
}
