using System;

namespace Bloom.Ui;

/// How many labels fit under the date. Narrow columns keep the same day targets and show event dots instead.
internal sealed record MonthCell(bool Small, int Chips, int TodayChips)
{
    /// What a cell shows before its height is known.
    public static readonly MonthCell Tall = new(false, 2, 2) { ShowTime = true };

    /// Below this height a cell is drawn in the small measures.
    private const double SmallBelow = 68, LabelsFrom = 72, TimeFrom = 100;

    public bool ShowTime { get; private init; }
    public bool Tight { get; private init; }

    // the small measures, and those of a cell with the room
    public double Top => Small ? 2 : 3;
    public double Side => Small ? 4 : 6;
    public double Line => 18;
    public const double TodaySize = 18;
    public double TodayLine => Math.Max(TodaySize, Line);
    public double Number => TextSize.Small;
    public double Chip => 15;
    public double ChipGap => 1;

    /// The measures for a cell `height` high under the month's tall heading. A small cell has `more` besides, which the
    /// small heading leaves it.
    public static MonthCell For(double height, double more, double width = double.PositiveInfinity)
    {
        if (width < LabelsFrom) return new(true, 0, 0) { Tight = height < 28 };
        bool small = height < SmallBelow;
        if (small) height += more;
        var one = new MonthCell(small, 0, 0);
        int Room(double line) => Math.Max(0, (int)((height - one.Top - line - 3) / (one.Chip + one.ChipGap)));
        return new(small, Room(one.Line), Room(one.TodayLine)) { ShowTime = width >= TimeFrom, Tight = height < 28 };
    }
}
