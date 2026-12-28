using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

namespace Bloom.Ui;

/// What stands at a header's or a footer's right end where it may be more than a narrow window holds: the parts in a
/// line, those marked with SetGives going first where they do not fit (1, then 2). `title` is what it stands beside, in
/// the same cell and measured before it.
internal sealed class HeadEnd(UIElement? title = null) : Panel
{
    /// The least between the title and the parts.
    private const double TitleGap = 12;

    /// An action keeps its sign even beside a long title. Under this width the sign stands alone.
    public const double Sign = 12, Lead = 8, Reserve = Sign + Lead + TitleGap;
    private const double WithWords = 230;

    public static readonly DependencyProperty GivesProperty = DependencyProperty.RegisterAttached("Gives", typeof(int), typeof(HeadEnd), new PropertyMetadata(0));

    public static int GetGives(UIElement e) => (int)e.GetValue(GivesProperty);

    public static void SetGives(UIElement e, int order) => e.SetValue(GivesProperty, order);

    private readonly HashSet<UIElement> gone = [];

    protected override Size MeasureOverride(Size available)
    {
        gone.Clear();
        double wide = 0, tall = 0;
        double room = title is null ? available.Width : available.Width - title.DesiredSize.Width - TitleGap;
        foreach (UIElement c in InternalChildren)
        {
            double limit = double.PositiveInfinity;
            if (c is Border { Child: HeadEnd })
            {
                // The title has already left room for the sign. The action itself gives up just its words.
                room += Reserve;
                limit = available.Width < WithWords ? Sign + Lead : Math.Max(Sign + Lead, room);
            }
            c.Measure(new Size(limit, double.PositiveInfinity));
            wide += c.DesiredSize.Width;
        }
        while (wide > room)
        {
            UIElement? next = null;
            foreach (UIElement c in InternalChildren)
                if (GetGives(c) > 0 && !gone.Contains(c) && (next is null || GetGives(c) < GetGives(next))) next = c;
            if (next is null) break;
            wide -= next.DesiredSize.Width;
            gone.Add(next);
        }
        foreach (UIElement c in InternalChildren)
            if (gone.Contains(c)) c.Measure(default);
            else tall = Math.Max(tall, c.DesiredSize.Height);
        return new Size(wide, tall);
    }

    protected override Size ArrangeOverride(Size final)
    {
        double x = 0;
        foreach (UIElement c in InternalChildren)
        {
            if (gone.Contains(c))
            {
                c.Arrange(default);
                continue;
            }
            c.Arrange(new Rect(x, 0, c.DesiredSize.Width, final.Height));
            x += c.DesiredSize.Width;
        }
        return final;
    }
}
