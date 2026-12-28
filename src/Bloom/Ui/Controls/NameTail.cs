using System;
using System.Windows;
using System.Windows.Controls;

namespace Bloom.Ui;

/// A name and the words after it on one line (TokenViews' rows: a session's title, then where it ran, its folder and
/// effort). With room both are whole, the tail right after the name; short of room the tail gives way first, all of it
/// where too little would be left to read, and only then the name is cut. Both are cut with an ellipsis (Theme.T's).
internal sealed class NameTail : Panel
{
    /// The least of a cut tail that is worth its place, with the room before it (NameFirst).
    private const double TailLeast = 56;

    private readonly TextBlock name, tail;

    public NameTail(TextBlock name, TextBlock tail)
    {
        this.name = name;
        this.tail = tail;
        Children.Add(name);
        Children.Add(tail);
    }

    /// The name's and the tail's widths on a line `width` wide, from what each wants: the name whole as long as it can be.
    public static (double name, double tail) NameFirst(double width, double name, double tail)
    {
        if (!double.IsFinite(width) || name + tail <= width) return (name, tail);
        double left = width - name;
        return (Math.Min(name, width), left >= TailLeast ? left : 0);
    }

    protected override Size MeasureOverride(Size available)
    {
        var free = new Size(double.PositiveInfinity, available.Height);
        name.Measure(free);
        tail.Measure(free);
        var (n, t) = NameFirst(available.Width, name.DesiredSize.Width, tail.DesiredSize.Width);
        name.Measure(new Size(n, available.Height));
        tail.Measure(new Size(t, available.Height));
        return new Size(n + t, Math.Max(name.DesiredSize.Height, tail.DesiredSize.Height));
    }

    protected override Size ArrangeOverride(Size final)
    {
        var (n, t) = NameFirst(final.Width, name.DesiredSize.Width, tail.DesiredSize.Width);
        name.Arrange(new Rect(0, 0, n, final.Height));
        tail.Arrange(new Rect(n, 0, t, final.Height));
        return final;
    }
}
