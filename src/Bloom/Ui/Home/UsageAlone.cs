using System;
using System.Linq;
using System.Windows;

namespace Bloom.Ui;

/// The one account of a block that has no other: its name is the block's head. With a gauge for each of its limits these stand
/// under it, beside each other or one under another, larger where the place is higher (Every).
internal static class UsageAlone
{
    /// The least it takes for the figure at the end of the name's line in the lowest place, and there for the reset beside it.
    private const double AcrossLeast = 260, ResetLeast = 190;

    /// The middle of the line with its name.
    private const double First = 18;

    /// From where on the gauges of its limits stand under the name, how far one under the other is from it at the most, on a
    /// line each or not, and the sizes their figures may have.
    private const double Under = 34, LineMost = 28, StepMost = 44;
    private static readonly double[] Sizes = [30, 24, 19, UsageMeters.Small];

    /// The block's plate itself is the gauge of the edge shape (Edge), so its corners are the plate's.
    public static FrameworkElement Edge(UsageFace f) => f.Edge(() => Radii.Card);

    /// The account with a gauge for each limit on its page; null: it has one alone, or they have no room.
    private static Placed? Every(UsageFace f, double wide, double high)
    {
        if (f is not { Every: true, Says.Page.Limits: { Count: > 1 } limits }) return null;
        double left = high - Under;
        bool row = UsageMeters.Wide(limits.Count, UsageMeters.Least(f.Says)) <= wide;
        var lines = row ? null : UsageMeters.OnLines([f.Says], wide);
        var (one, step) = UsageMeters.Piled(lines is not null);
        double least = row ? one : (limits.Count - 1) * step + one;
        if (!row && (UsageMeters.Least(f.Says) > wide || least > left)) return null;
        var on = new Placed(wide, high);
        on.Put(f.Mark(), 0, First - UsageFace.MarkSize / 2, UsageFace.MarkSize, UsageFace.MarkSize);
        var tells = f.TellsLine();
        tells.Measure(new Size(wide, high));
        double taken = tells.DesiredSize.Width + UsageFace.Between;
        bool told = UsageFace.NameFrom + f.NameWide + taken <= wide;
        if (told) on.End(tells, wide, First);
        else if (least + UsageFace.LineHigh <= left)
        {
            on.Line(tells, 0, high - UsageFace.LineHigh / 2, wide);
            left -= UsageFace.LineHigh;
        }
        on.Line(f.Name(), UsageFace.NameFrom, First, wide - UsageFace.NameFrom - (told ? taken : 0));
        if (row)
        {
            var said = UsageMeters.Said([f.Says], wide);
            bool resets = said != UsageMeters.Reset.None && UsageMeters.High(true) <= left;
            double size = Sizes.First(s => s == UsageMeters.Small || UsageMeters.High(resets, s) <= left && UsageMeters.Wide(limits.Count, UsageMeters.Least(f.Says, s)) <= wide);
            UsageMeters.Row(on, f, limits, 0, Math.Round(Under + (left - UsageMeters.High(resets, size)) / 2), wide, resets ? said : UsageMeters.Reset.None, size);
            return on;
        }
        step = Math.Min(lines is null ? StepMost : LineMost, (left - one) / (limits.Count - 1));
        UsageMeters.Pile(on, f, limits, Under + (left - one - (limits.Count - 1) * step) / 2, step, wide, lines);
        return on;
    }

    public static Placed Draw(UsageFace f, double wide, double high, int rows)
    {
        if (Every(f, wide, high) is { } every) return every;
        var on = new Placed(wide, high);
        on.Put(f.Mark(), 0, First - UsageFace.MarkSize / 2, UsageFace.MarkSize, UsageFace.MarkSize);
        var bar = f.Bar();
        void Bar(double middle)
        {
            if (bar is not null) on.Put(bar, 0, middle - bar.Height / 2, wide, bar.Height);
        }
        if (rows <= 2)
        {
            const double size = 32;
            if (wide >= AcrossLeast)
            {
                var end = on.End(f.End(size, wide / 2), wide, 20);
                end.Measure(new Size(wide, high));
                on.Line(f.Name(), UsageFace.NameFrom, First, wide - UsageFace.NameFrom - end.DesiredSize.Width - UsageFace.Between);
                Bar(45);
                on.Put(f.Foot(wide, 2), 0, 64 - First, wide, 2 * First);
                return on;
            }
            on.Line(f.Name(), UsageFace.NameFrom, First, wide - UsageFace.NameFrom);
            var main = on.Line(f.End(size, wide), -UsageFace.Out(size), 54);
            main.Measure(new Size(wide, high));
            double free = wide - main.DesiredSize.Width - UsageFace.Between;
            if (f.Tightest(free) is { } limit) on.End(limit, wide, 60);
            else if (wide > ResetLeast && f.Reset(free) is { } reset) on.End(reset, wide, 60);
            return on;
        }
        // the figure under the name, the other limits in two lines at its end, and when it fills up again at the foot
        bool tall = rows > 3, large = f.Shape is UsageShape.Number or UsageShape.Edge;
        double figure = f.Shape == UsageShape.Number ? 56 : large || tall ? 42 : 32, middle = large ? tall ? 76 : 62 : tall ? 62 : 54, foot = tall ? 127 : 99;
        var about = f.AboutLine();
        about?.Measure(new Size(wide, high));
        double taken = about is null ? 0 : about.DesiredSize.Width + UsageFace.Between;
        bool beside = about is not null && taken + UsageFace.NameFrom + f.NameWide <= wide;
        if (beside) on.End(about!, wide, First);
        on.Line(f.Name(), UsageFace.NameFrom, First, wide - UsageFace.NameFrom - (beside ? taken : 0));
        var value = on.Line(f.End(figure, wide), -UsageFace.Out(figure), middle);
        value.Measure(new Size(wide, high));
        double room = wide - value.DesiredSize.Width - UsageFace.Between;
        if (f.Other(0, room) is { } other) on.End(other, wide, middle - 10);
        if (f.Other(1, room) is { } second) on.End(second, wide, middle + 7);
        Bar(tall ? 105 : 81);
        on.Put(f.Foot(wide, 0, about: !beside), 0, foot - First, wide, 2 * First);
        return on;
    }
}
