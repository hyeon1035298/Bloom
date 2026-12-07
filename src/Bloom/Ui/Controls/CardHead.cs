using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Bloom.Ui;

/// A usage card's top line (HomeViews.Card): its mark and name at the left, the plan badge and what else there is (the
/// pager, the age) at the right, each in the middle of the line's height. When the name and the badge don't both fit
/// whole, the badge goes under the name instead, so the name is cut only when it alone is wider than its room (three
/// cards in a 360 px home column cut "Claude" to "Cl…" beside "Ultra").
internal sealed class CardHead : Panel
{
    /// The space between the name's line and the badge under it.
    private const double UnderGap = 2;

    private readonly UIElement mark;
    private readonly TextBlock name;
    private readonly FrameworkElement? badge;
    private readonly UIElement[] after;
    private bool under;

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

    private double Side => mark.DesiredSize.Width + after.Sum(a => a.DesiredSize.Width);

    private double Line => Math.Max(name.DesiredSize.Height,
        Math.Max(mark.DesiredSize.Height, Math.Max(under ? 0 : badge?.DesiredSize.Height ?? 0, after.Select(a => a.DesiredSize.Height).DefaultIfEmpty(0).Max())));

    protected override Size MeasureOverride(Size available)
    {
        var free = new Size(double.PositiveInfinity, double.PositiveInfinity);
        foreach (UIElement c in InternalChildren) c.Measure(free);
        double badgeWidth = badge?.DesiredSize.Width ?? 0, whole = name.DesiredSize.Width;
        double room = double.IsFinite(available.Width) ? Math.Max(0, available.Width - Side) : double.PositiveInfinity;
        under = badge is not null && whole + badgeWidth > room;
        name.Measure(new Size(Math.Max(0, Math.Min(whole, under ? room : room - badgeWidth)), double.PositiveInfinity));
        double width = double.IsFinite(available.Width) ? available.Width : Side + whole + badgeWidth;
        return new Size(width, Line + (under ? UnderGap + badge!.DesiredSize.Height : 0));
    }

    protected override Size ArrangeOverride(Size final)
    {
        double line = Line;
        void Put(UIElement e, double x, double y) => e.Arrange(new Rect(x, y, e.DesiredSize.Width, e.DesiredSize.Height));
        double Mid(UIElement e) => (line - e.DesiredSize.Height) / 2;

        Put(mark, 0, Mid(mark));
        double nameX = mark.DesiredSize.Width;
        Put(name, nameX, Mid(name));
        double right = final.Width;
        for (int i = after.Length - 1; i >= 0; i--)
        {
            right -= after[i].DesiredSize.Width;
            Put(after[i], right, Mid(after[i]));
        }
        if (badge is null) return final;
        if (under) // its own left margin (the gap from the name beside it) hangs left of the name's edge
            Put(badge, nameX - badge.Margin.Left, line + UnderGap);
        else
            Put(badge, right - badge.DesiredSize.Width, Mid(badge));
        return final;
    }
}
