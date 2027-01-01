using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace Bloom.Ui;

/// An account in a list of them, over the whole width: on one line in a low place, on two with the gauge between the name and
/// the figure, and in a high one with the gauge over all of the width. In the edge shape it is a card whose edge is the gauge.
/// With a gauge for each of its limits these share the line (Every).
internal static class UsageLines
{
    /// From so high on it has two lines, and three.
    private const double TwoLeast = 47.9, ThreeLeast = 67;

    /// What the figure has at the end of the line, and the least an account takes for a chip after its name and for a second
    /// limit.
    private const double Figure = 66, ChipLeast = 230, SecondLeast = 300;

    /// Where the gauges of a list start at the least, after the longest name (`After`) and at the most, as a part of the width;
    /// how much further on they do where the names of the limits come first.
    private const double TabLeast = 90, After = 8, TabMost = 0.35, NamesAfter = 8;

    /// With a gauge for each limit: how high the line with the name is over them, from how high a place on they go under it
    /// where they have no room beside it, from how high on a name beside them has a line under it for whose account it is, and
    /// from how high on there is one for the resets, beside the name and under it.
    private const double NameHigh = 24, UnderLeast = 53, WhoseLeast = 40, ResetsLeast = 56, ResetsUnderLeast = 76;

    /// The size of an amount of money among them.
    private const double Amount = 17;

    /// A card with an edge: how much less than its place it is high, the highest, what is in it from its sides, and where the
    /// small words end before the figure.
    private const double EdgeRoom = 8, LowEdgeRoom = 4, EdgeMost = 72, Inset = 14, EdgeFigure = 84, EdgeChipLeast = 330;

    /// Where the gauges start in a list `wide` across whose longest name is `name` wide.
    public static double Tab(double name, double wide) => Math.Round(Math.Clamp(UsageFace.NameFrom + name + After, TabLeast, Math.Max(TabLeast, TabMost * wide)));

    /// The same for a list with a gauge for each limit. `under`: they stand under the names, as one of the accounts has no room
    /// for all of its own beside them, or the place is so high that they can have the whole width. `said`: how they say when
    /// they fill up again, where there is a line for that.
    public static double Tab(IReadOnlyList<UsageFace> accounts, double wide, double high, out bool under, out UsageMeters.Reset said)
    {
        double tab = Tab(accounts.Max(f => f.NameWide) + NamesAfter, wide);
        under = high >= ThreeLeast || high >= UnderLeast && accounts.Any(f => f.Says.Pages.Any(p => p.Limits.Count > UsageMeters.Room(wide - tab, UsageMeters.Least(f.Says))));
        said = UsageMeters.Said(accounts.Select(f => f.Says), under ? wide : wide - tab);
        return tab;
    }

    /// An account with a gauge for each of its limits, which start at `tab`.
    public static Placed Every(UsageFace f, double wide, double high, double tab, bool under, UsageMeters.Reset said)
    {
        var on = new Placed(wide, high);
        bool resets = said != UsageMeters.Reset.None && high >= (under ? ResetsUnderLeast : ResetsLeast), two = !under && high >= WhoseLeast;
        double meters = UsageMeters.High(resets), from = under ? 0 : tab, top = Math.Round((high - meters - (under ? NameHigh : 0)) / 2) + (under ? NameHigh : 0);
        double first = under ? top - NameHigh + UsageFace.LineHigh / 2 : two ? top + UsageFace.LineHigh / 2 : high / 2, room = tab - After - UsageFace.NameFrom;
        on.Put(f.Mark(), 0, first - UsageFace.MarkSize / 2, UsageFace.MarkSize, UsageFace.MarkSize);
        double end = under ? wide : wide - UsageFace.ReadingMost(UsageMeters.Small);
        if (under && f.Says.Page is not null && f.Reads(wide / 2, figure: false) is { } age)
        {
            on.End(age, wide, first).Measure(new Size(wide, high));
            end = wide - age.DesiredSize.Width;
        }
        on.Line(f.Name(under), UsageFace.NameFrom, first, under ? end - (end < wide ? UsageFace.Between : 0) - UsageFace.NameFrom : room);
        if (two && f.UnderName(0) is { } told) on.Line(told, UsageFace.NameFrom, resets ? top + meters - UsageFace.LineHigh / 2 : first + UsageFace.LineHigh, room);
        if (f.Says.Page is null)
        {
            // an amount of money after its word, or the way back in
            double line = under ? top + UsageFace.LineHigh / 2 : first;
            var amount = on.End(f.End(Amount, wide / 2), wide, line);
            amount.Measure(new Size(wide, high));
            double to = wide - amount.DesiredSize.Width;
            on.Put(f.Foot(Math.Max(0, to - UsageFace.Between - from), 0), from, line - UsageFace.LineHigh, Math.Max(0, to - UsageFace.Between - from), 2 * UsageFace.LineHigh);
            on.Tag = new UsageCard.ToolLine(UsageFace.NameFrom + f.NameWide + After, to - After, first);
            return on;
        }
        var shown = f.Shown(UsageMeters.Room(wide - from, UsageMeters.Least(f.Says)));
        UsageMeters.Row(on, f, shown, from, top, wide - from, resets ? said : UsageMeters.Reset.None);
        on.Tag = new UsageCard.ToolLine(UsageFace.NameFrom + f.NameWide + After, end - (end < wide ? After : 0), first);
        return on;
    }

    public static Placed Draw(UsageFace f, double wide, double high, double tab)
    {
        if (f.Shape == UsageShape.Edge) return Edged(f, wide, high);
        var on = new Placed(wide, high);
        double middle = high / 2, name = tab - After - UsageFace.NameFrom;
        var bar = f.Bar();
        void Mark(double at) => on.Put(f.Mark(), 0, at - UsageFace.MarkSize / 2, UsageFace.MarkSize, UsageFace.MarkSize);
        void Line(FrameworkElement part, double x, double at, double to) => on.Put(part, x, at - UsageFace.LineHigh, to - x, 2 * UsageFace.LineHigh);
        void Bar(double x, double at, double to)
        {
            if (bar is not null) on.Put(bar, x, at - bar.Height / 2, to - x, bar.Height);
        }
        // where the end of the line is a button or an amount of money the words keep clear of it
        double End(double size, double at)
        {
            var end = on.End(f.End(size, wide / 2), wide, at);
            end.Measure(new Size(wide, high));
            on.Tag = new UsageCard.ToolLine(UsageFace.NameFrom + f.NameWide + After, wide - end.DesiredSize.Width - After, at);
            return Math.Min(wide - Figure, wide - end.DesiredSize.Width - UsageFace.Between);
        }
        if (high < TwoLeast)
        {
            double to = End(21, middle);
            Mark(middle);
            on.Line(f.Name(false), UsageFace.NameFrom, middle, name);
            if (bar is null) Line(f.Foot(to - tab, 0), tab, middle, to);
            else Bar(tab, middle, to);
            return on;
        }
        if (high < ThreeLeast)
        {
            double to = End(bar is null ? 28 : 24, bar is null ? middle - 9 : middle - 10), under = middle + 10;
            Mark(middle - 10);
            on.Line(f.Name(false), UsageFace.NameFrom, middle - 10, bar is null ? to - UsageFace.NameFrom : name);
            Bar(tab, middle - 10, to);
            if (f.Says.Page is null)
            {
                Line(f.Foot(to - UsageFace.NameFrom, 0), UsageFace.NameFrom, under, to);
                return on;
            }
            if (f.Told() is { } told) on.Line(told, UsageFace.NameFrom, under, name);
            Line(f.Foot(wide - tab, wide > SecondLeast ? 2 : 1), tab, under, wide);
            return on;
        }
        double first = bar is null ? middle - 13 : middle - 21, end = End(bar is null ? 34 : 24, bar is null ? middle - 11 : first);
        Mark(first);
        on.Line(f.Name(wide > ChipLeast), UsageFace.NameFrom, first, end - UsageFace.NameFrom);
        Bar(0, middle, wide);
        Line(f.Foot(wide, wide > SecondLeast ? 2 : 1), 0, bar is null ? middle + 17 : middle + 19, wide);
        return on;
    }

    private static Placed Edged(UsageFace f, double wide, double high)
    {
        var on = new Placed(wide, high);
        double tall = Math.Min(EdgeMost, high - (high < TwoLeast ? LowEdgeRoom : EdgeRoom)), middle = high / 2, from = Inset + UsageFace.NameFrom;
        bool two = tall >= TwoLeast;
        on.Put(f.Edge(() => Radii.Raised), 0, (high - tall) / 2, wide, tall);
        var end = on.End(f.End(two ? 26 : 21, wide / 2), wide - Inset, middle);
        end.Measure(new Size(wide, high));
        on.Tag = new UsageCard.ToolLine(from + f.NameWide + After, wide - Inset - end.DesiredSize.Width - After, middle);
        double to = Math.Min(wide - EdgeFigure, wide - Inset - end.DesiredSize.Width - UsageFace.Between), room = to - from - f.NameWide - UsageFace.Between;
        // the words before the figure, in one line or two; too narrow for that, under the name
        bool limits = f.Says.Page is not null, under = two && (!limits || room < RoomLeast);
        var reset = under ? null : limits ? f.Reset(room) : f.Foot(room, 0);
        double named = middle - (under ? UsageFace.LineHigh / 2 + 1 : 0), words = reset is null ? 0 : WordsOf(reset);
        on.Put(f.Mark(), Inset, middle - UsageFace.MarkSize / 2, UsageFace.MarkSize, UsageFace.MarkSize);
        on.Line(f.Name(wide > EdgeChipLeast), from, named, (words > 0 ? to - words - UsageFace.Between : to) - from);
        if (under) on.Put(f.Foot(to - from, 0), from, middle + UsageFace.LineHigh / 2 + 1 - UsageFace.LineHigh, to - from, 2 * UsageFace.LineHigh);
        else
        {
            var other = two ? f.Other(0, room) : null;
            if (reset is not null) on.End(reset, to, other is null ? middle : middle + UsageFace.LineHigh / 2);
            if (other is not null) on.End(other, to, reset is null ? middle : middle - UsageFace.LineHigh / 2);
        }
        return on;
    }

    /// The least before the figure for the words there.
    private const double RoomLeast = 76;

    private static double WordsOf(FrameworkElement words)
    {
        words.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return words.DesiredSize.Width;
    }
}
