using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace Bloom.Ui;

/// Limits with a gauge of their own each. Beside each other (Row) they are all as wide as the next and fill the width
/// together: the name and the figure on a line, the gauge under both, and where there is a line for it when the limit fills
/// up again. One under another (Pile) they are the same, or each has all of it on one line.
internal static class UsageMeters
{
    /// The size of a figure that is one of many.
    public const double Small = 15;

    /// Between two beside each other, from a name to its figure, and the widest a name gets there: a model's may be a long one.
    private const double Between = 18, NameGap = 6, NameMost = 44;

    /// From under the line with the figure to the middle of the gauge, and from there to that of the words under it.
    private const double GaugeAfter = 6.5, ResetAfter = 15;

    /// How much lower than the middle of a larger figure its name is, as a part of what it is larger: both on one base line.
    private const double Lower = 0.3;

    /// One on a line of its own: how high that is at the least, between its parts, and the shortest gauge.
    private const double LineLeast = 16, PartGap = 10, GaugeLeast = 56;

    /// From the gauge of one to the name of the next under it, at the least.
    private const double Apart = 6;

    /// What is said of when a limit fills up again: nothing, "4일 뒤" or "4일 뒤 초기화".
    internal enum Reset { None, Short, Whole }

    /// Where the parts of such a line stand, the same for all that belong together: the gauge from `From` on, and `End` at
    /// the line's end for the reset (0: that has no room).
    internal readonly record struct Columns(double From, double End);

    private static double Line(double size) => Math.Max(UsageFace.LineHigh, size);

    /// How high one is, with the words under its gauge or without.
    public static double High(bool resets, double size = Small) => Line(size) + GaugeAfter + (resets ? ResetAfter + UsageFace.LineHigh / 2 : UsageFace.MeterHigh / 2);

    /// How wide each limit of `says` has to be whatever it comes to: the longest name and a full hundred after it.
    public static double Least(UsageSays says, double size = Small) =>
        Math.Min(NameMost, says.Pages.SelectMany(p => p.Limits).Select(UsageFace.CalledWide).DefaultIfEmpty().Max()) + NameGap + UsageFace.ReadingMost(size);

    /// How wide `count` of them are that have `least` each.
    public static double Wide(int count, double least) => count * least + (count - 1) * Between;

    /// How many of them have `least` each in `wide`.
    public static int Room(double wide, double least) => Math.Max(1, (int)((wide + Between) / (least + Between)));

    /// The places on a line for the limits of all `accounts`; null: it is too narrow for one.
    public static Columns? OnLines(IReadOnlyList<UsageSays> accounts, double wide)
    {
        var limits = accounts.SelectMany(a => a.Pages).SelectMany(p => p.Limits).ToList();
        double from = Math.Min(NameMost, limits.Select(UsageFace.CalledWide).DefaultIfEmpty().Max()) + PartGap;
        double gauge = wide - from - PartGap - UsageFace.ReadingMost(Small);
        double end = limits.Select(l => l.Until).OfType<string>().Select(UsageFace.SmallWide).DefaultIfEmpty(-PartGap).Max() + PartGap;
        return gauge < GaugeLeast ? null : new(from, gauge - end >= GaugeLeast ? end : 0);
    }

    /// How high one of a pile is, on a line or with the words under its gauge or without, and how far under it the next at the
    /// least.
    public static (double High, double Step) Piled(bool lines, bool resets = false) => lines ? (LineLeast, LineLeast) : (High(resets), High(resets) + Apart);

    /// The longest words of that which have room under every gauge of `accounts`: as many beside each other in `wide` as an
    /// account has limits, or (`row` off) one under another. All say it alike; None: there is nothing to say.
    public static Reset Said(IEnumerable<UsageSays> accounts, double wide, bool row = true)
    {
        var said = Reset.None;
        foreach (var a in accounts)
            foreach (var page in a.Pages)
            {
                double each = Each(wide, row ? Math.Min(page.Limits.Count, Room(wide, Least(a))) : 1);
                foreach (string words in page.Limits.Select(l => l.Resets).OfType<string>())
                {
                    if (UsageFace.SmallWide(words) > each) return Reset.Short;
                    said = Reset.Whole;
                }
            }
        return said;
    }

    private static double Each(double wide, int count) => (wide - Between * (count - 1)) / count;

    /// `limits` beside each other from `x` on, `top` their upper edge.
    public static void Row(Placed on, UsageFace f, IReadOnlyList<UsageSay> limits, double x, double top, double wide, Reset resets, double size = Small)
    {
        double each = Each(wide, limits.Count);
        for (int i = 0; i < limits.Count; i++)
        {
            double from = Math.Round(x + i * (each + Between)), to = i == limits.Count - 1 ? x + wide : Math.Round(x + i * (each + Between) + each);
            One(on, f, limits[i], from, top, to - from, resets, size);
        }
    }

    /// `limits` one under another, each `step` under the one before it; `lines`: on a line each.
    public static void Pile(Placed on, UsageFace f, IReadOnlyList<UsageSay> limits, double top, double step, double wide, Columns? lines, Reset resets = Reset.None)
    {
        for (int i = 0; i < limits.Count; i++)
        {
            double at = Math.Round(top + i * step);
            if (lines is { } columns) OnLine(on, f, limits[i], at + LineLeast / 2, wide, columns);
            else One(on, f, limits[i], 0, at, wide, resets, Small);
        }
    }

    private static void One(Placed on, UsageFace f, UsageSay limit, double x, double top, double wide, Reset resets, double size)
    {
        double line = top + Line(size) / 2, gauge = top + Line(size) + GaugeAfter;
        var figure = on.End(f.Reading(limit, size), x + wide, line);
        figure.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        on.Line(f.Called(limit), x, line + Lower * (size - Small), wide - Math.Ceiling(figure.DesiredSize.Width) - NameGap);
        var bar = f.Meter(limit);
        on.Put(bar, x, gauge - bar.Height / 2, wide, bar.Height);
        string? words = resets switch { Reset.Whole => limit.Resets, Reset.Short => limit.Until, _ => null };
        if (words is not null && UsageFace.SmallWide(words) <= wide) on.Line(f.Small(words), x, gauge + ResetAfter, wide);
    }

    private static void OnLine(Placed on, UsageFace f, UsageSay limit, double middle, double wide, Columns at)
    {
        double to = wide - at.End;
        on.Line(f.Called(limit), 0, middle, at.From - PartGap);
        on.End(f.Reading(limit, Small), to, middle);
        var bar = f.Meter(limit);
        on.Put(bar, at.From, middle - bar.Height / 2, to - UsageFace.ReadingMost(Small) - PartGap - at.From, bar.Height);
        if (at.End > 0 && limit.Until is { } until) on.End(f.Small(until), wide, middle);
    }
}
