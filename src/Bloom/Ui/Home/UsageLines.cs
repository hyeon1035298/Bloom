using System;
using System.Windows;

namespace Bloom.Ui;

/// An account in a list of them, over the whole width: on one line in a low place, on two with the gauge between the name and
/// the figure, and in a high one with the gauge over all of the width. In the edge shape it is a card whose edge is the gauge.
internal static class UsageLines
{
    /// From so high on it has two lines, and three.
    private const double TwoLeast = 47.9, ThreeLeast = 67;

    /// What the figure has at the end of the line, and the least an account takes for a chip after its name and for a second
    /// limit.
    private const double Figure = 66, ChipLeast = 230, SecondLeast = 300;

    /// Where the gauges of a list start at the least, after the longest name (`After`) and at the most, as a part of the width.
    private const double TabLeast = 90, After = 8, TabMost = 0.35;

    /// A card with an edge: how much less than its place it is high, the highest, what is in it from its sides, and where the
    /// small words end before the figure.
    private const double EdgeRoom = 8, LowEdgeRoom = 4, EdgeMost = 72, Inset = 14, EdgeFigure = 84, EdgeChipLeast = 330;

    /// Where the gauges start in a list `wide` across whose longest name is `name` wide.
    public static double Tab(double name, double wide) => Math.Round(Math.Clamp(UsageFace.NameFrom + name + After, TabLeast, Math.Max(TabLeast, TabMost * wide)));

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
