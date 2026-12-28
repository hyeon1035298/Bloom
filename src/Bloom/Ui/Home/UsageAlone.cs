using System.Windows;

namespace Bloom.Ui;

/// The one account of a block that has no other: its name is the block's head.
internal static class UsageAlone
{
    /// The least it takes for the figure at the end of the name's line in the lowest place, and there for the reset beside it.
    private const double AcrossLeast = 260, ResetLeast = 190;

    /// The middle of the line with its name.
    private const double First = 18;

    /// The block's plate itself is the gauge of the edge shape (Edge), so its corners are the plate's.
    public static FrameworkElement Edge(UsageFace f) => f.Edge(() => Radii.Card);

    public static Placed Draw(UsageFace f, double wide, double high, int rows)
    {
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
