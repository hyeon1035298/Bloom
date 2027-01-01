using System;
using System.Windows;

namespace Bloom.Ui;

/// An account in its part of a wide block, beside the others, in large numbers or on a card whose edge is the gauge: its name
/// and the figure under it with the other limits and the reset at its end. In the lowest place the figure stands at the end of
/// the name's line. With a gauge of its own it is a UsageRail.
internal static class UsageCell
{
    /// From the sides of a card with an edge of its own to what is on it.
    private const double Inset = 14;

    /// The middle of the line with the name, and the least the words take for a chip after it and for a second limit.
    private const double First = 18, ChipLeast = 170, SecondLeast = 220;

    public static Placed Draw(UsageFace f, double wide, double high, int rows)
    {
        bool edged = f.Shape == UsageShape.Edge;
        double from = edged ? Inset : 0, to = wide - from, room = to - from;
        var on = new Placed(wide, high);
        if (edged) on.Put(f.Edge(() => Radii.Raised), 0, 0, wide, high);
        on.Put(f.Mark(), from, First - UsageFace.MarkSize / 2, UsageFace.MarkSize, UsageFace.MarkSize);
        void Foot(double middle, int most, bool about) => on.Put(f.Foot(room, most, about), from, middle - First, room, 2 * First);
        int second = room > SecondLeast ? 2 : 1;
        bool back = f.Says.SignedOut is not null;
        if (rows <= 2 && !back)
        {
            const double size = 24;
            var end = on.End(f.End(size, room / 2), to, First);
            end.Measure(new Size(room, high));
            on.Line(f.Name(false), from + UsageFace.NameFrom, First, room - UsageFace.NameFrom - end.DesiredSize.Width - UsageFace.Between / 2);
            Foot(50, second, true);
            return on;
        }
        on.Line(f.Name(room > ChipLeast), from + UsageFace.NameFrom, First, room - UsageFace.NameFrom);
        if (back)
        {
            var button = on.Line(f.End(0, room), from, rows <= 2 ? 50 : 56);
            button.ToolTip = UsageParts.OutWords;
            if (rows > 2) Foot(rows > 3 ? 86 : 84, 0, false);
            return on;
        }
        bool tall = rows > 3;
        double figure = tall ? 56 : 42, middle = tall ? 78 : edged ? 66 : 68;
        // An API balance is ambiguous without its label. In a short cell let the
        // figure give up space to the label before measuring the number.
        var label = !tall && f.Says.Balance is not null ? f.Reset(room) : null;
        label?.Measure(new Size(room, high));
        double available = label is null ? room : Math.Max(1, room - Math.Ceiling(label.DesiredSize.Width) - UsageFace.Between);
        var value = on.Line(f.End(figure, available), from - UsageFace.Out(figure), middle);
        value.Measure(new Size(room, high));
        // at the figure's end the other limit over the reset, or in a tall place under it on a line for both
        double beside = room - value.DesiredSize.Width - UsageFace.Between;
        if (!tall)
        {
            const double last = 81;
            if ((label ?? f.Reset(beside)) is { } reset) on.End(reset, to, last);
            if (f.Other(0, beside) is { } other) on.End(other, to, last - UsageFace.LineHigh);
        }
        if (tall) Foot(edged ? 124 : 130, second, true);
        return on;
    }
}
