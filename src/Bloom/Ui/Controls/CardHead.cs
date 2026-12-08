using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Bloom.Ui;

/// A usage card's top line (HomeViews.Card): its mark and name at the left, the plan badge and what else there is (the
/// pager, the age) at the right, each in the middle of the line's height. The line is always one line, so the cards in a
/// row keep their usage lines level: in a narrow card the name gives way and ends in "…", the badge stays whole.
internal sealed class CardHead : Panel
{
    private readonly UIElement mark;
    private readonly TextBlock name;
    private readonly FrameworkElement? badge;
    private readonly UIElement[] after;

    public CardHead(UIElement mark, TextBlock name, FrameworkElement? badge, params UIElement?[] after)
    {
        this.mark = mark;
        this.name = name;
        this.badge = badge;
        this.after = after.OfType<UIElement>().ToArray();
        Children.Add(mark);
        Children.Add(name);
        if (badge is not null) Children.Add(badge);
        foreach (var a in this.after) Children.Add(a);
    }

    private double Side => mark.DesiredSize.Width + (badge?.DesiredSize.Width ?? 0) + after.Sum(a => a.DesiredSize.Width);

    private double Line => Math.Max(name.DesiredSize.Height,
        Math.Max(mark.DesiredSize.Height, Math.Max(badge?.DesiredSize.Height ?? 0, after.Select(a => a.DesiredSize.Height).DefaultIfEmpty(0).Max())));

    protected override Size MeasureOverride(Size available)
    {
        var free = new Size(double.PositiveInfinity, double.PositiveInfinity);
        foreach (UIElement c in InternalChildren) c.Measure(free);
        double whole = name.DesiredSize.Width;
        double room = double.IsFinite(available.Width) ? Math.Max(0, available.Width - Side) : double.PositiveInfinity;
        name.Measure(new Size(Math.Min(whole, room), double.PositiveInfinity));
        double width = double.IsFinite(available.Width) ? available.Width : Side + whole;
        return new Size(width, Line);
    }

    protected override Size ArrangeOverride(Size final)
    {
        double line = Line;
        void Put(UIElement e, double x) => e.Arrange(new Rect(x, (line - e.DesiredSize.Height) / 2, e.DesiredSize.Width, e.DesiredSize.Height));

        Put(mark, 0);
        Put(name, mark.DesiredSize.Width);
        double right = final.Width;
        for (int i = after.Length - 1; i >= 0; i--)
        {
            right -= after[i].DesiredSize.Width;
            Put(after[i], right);
        }
        if (badge is not null) Put(badge, right - badge.DesiredSize.Width);
        return final;
    }
}
