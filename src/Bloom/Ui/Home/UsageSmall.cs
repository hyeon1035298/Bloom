using System.Windows;

namespace Bloom.Ui;

/// An account in its small part of a narrow line with the others: its mark with its name where every one of them has the room,
/// the figure under it and the gauge, and as far down as the place goes when it fills up again and the other limits.
internal static class UsageSmall
{
    /// From the sides of a card with an edge of its own to what is on it, and from the mark to what stands beside it.
    private const double Inset = 8, Side = 6;

    /// The size of the figure, and the middle of the gauge.
    private const double Figure = 22, Gauge = 57;

    /// The middles of the mark, the figure and the first line of small words: with the gauge between the last two, without
    /// one, and on a card with an edge.
    private static readonly (double Mark, double Figure, double Words) Over = (9, 34, 79), Bare = (9, 34, 60), Edged = (15, 38, 60);

    /// What there is beside the mark in a part `wide` across.
    public static double Beside(UsageShape shape, double wide) => wide - (shape == UsageShape.Edge ? 2 * Inset : 0) - UsageFace.MarkSize - Side;

    /// `named`: its name stands beside the mark.
    public static Placed Draw(UsageFace f, double wide, double high, bool named)
    {
        bool edged = f.Shape == UsageShape.Edge;
        double from = edged ? Inset : 0, room = wide - 2 * from, beside = Beside(f.Shape, wide);
        var on = new Placed(wide, high);
        if (edged) on.Put(f.Edge(() => Radii.Raised), 0, 0, wide, high);
        var bar = f.Bar();
        var (mark, figure, words) = edged ? Edged : bar is null ? Bare : Over;
        on.Put(f.Mark(), from, mark - UsageFace.MarkSize / 2, UsageFace.MarkSize, UsageFace.MarkSize);
        on.Tag = new UsageCard.ToolLine(0, wide, mark);
        on.Line(f.End(Figure, room, small: true), from, figure);
        if (bar is not null) on.Put(bar, from, Gauge - bar.Height / 2, room, bar.Height);
        bool Low() => words + UsageFace.LineHigh / 2 > high;
        // what the figure is has to be said: beside the mark where there is no line for it
        var side = Low() ? f.Reads(beside) : null;
        bool limits = false;
        foreach (var (line, limit) in new[] { (f.Reads(room), false), (f.Says.Balance is null ? f.Reset(room) : null, false), (f.Other(0, room), true), (f.Other(1, room), true) })
        {
            if (line is null || Low()) continue;
            on.Line(line, from, words);
            words += UsageFace.LineHigh;
            limits |= limit;
        }
        if (side is null && named)
        {
            on.Line(f.Name(false), from + UsageFace.MarkSize + Side, mark, beside);
            beside -= f.NameWide + Side;
        }
        if (side is null && !limits) side = f.Tightest(beside);
        if (side is not null) on.End(side, from + room, mark);
        return on;
    }
}
