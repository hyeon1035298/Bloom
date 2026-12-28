using System;

namespace Bloom.Ui;

/// A day cell of the month (MonthView) as large as the window leaves it: its measures, and how many chips fit under its
/// number and under today's, which is larger.
internal sealed record MonthCell(bool Small, int Chips, int TodayChips)
{
    /// What a cell shows before its height is known.
    public static readonly MonthCell Tall = Of(false, 2, 2);

    /// Below this height a cell is drawn in the small measures.
    private const double SmallBelow = 88;

    // the small measures, and those of a cell with the room
    public double Top => Small ? 4 : 9;
    public double Side => Small ? 5 : 7;
    public double Line => Small ? 16 : 25;
    public const double TodaySize = 20;
    public double TodayLine => Math.Max(TodaySize, Line);
    public double Number => Small ? TextSize.Small : 15;
    public double Chip => Small ? 18 : 24;
    public double ChipGap => Small ? 2 : 4;

    /// The measures for a cell `height` high under the month's tall heading. A small cell has `more` besides, which the
    /// small heading leaves it.
    public static MonthCell For(double height, double more)
    {
        bool small = height < SmallBelow;
        if (small) height += more;
        var one = Of(small, 0, 0);
        int Room(double line) => Math.Max(0, (int)((height - one.Top - line - 3) / (one.Chip + one.ChipGap)));
        return Of(small, Room(one.Line), Room(one.TodayLine));
    }

    private static MonthCell Of(bool small, int chips, int todayChips) => new(small, chips, todayChips);
}
