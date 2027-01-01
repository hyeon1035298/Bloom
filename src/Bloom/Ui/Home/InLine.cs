using System;
using System.Windows;
using System.Windows.Controls;

namespace Bloom.Ui;

/// Words and small things after one another on a line, `gap` apart. Where they do not all fit the last ones are left out
/// whole, and only the first, when it is alone, is cut.
internal sealed class InLine : Panel
{
    private readonly double gap;
    private int shown;

    public InLine(double gap, params UIElement?[] parts)
    {
        this.gap = gap;
        foreach (var part in parts)
            if (part is not null) Children.Add(part);
    }

    protected override Size MeasureOverride(Size available)
    {
        (double wide, double high, shown) = (0, 0, 0);
        bool full = false;
        foreach (UIElement part in InternalChildren)
        {
            part.Measure(new Size(shown == 0 ? available.Width : double.PositiveInfinity, double.PositiveInfinity));
            double to = wide + (shown > 0 ? gap : 0) + part.DesiredSize.Width;
            if (full |= shown > 0 && to > available.Width)
            {
                part.Measure(default);
                continue;
            }
            (wide, high, shown) = (to, Math.Max(high, part.DesiredSize.Height), shown + 1);
        }
        return new Size(wide, high);
    }

    protected override Size ArrangeOverride(Size final)
    {
        double x = 0;
        for (int i = 0; i < InternalChildren.Count; i++)
        {
            var part = InternalChildren[i];
            if (i >= shown)
            {
                part.Arrange(default);
                continue;
            }
            part.Arrange(new Rect(x, 0, part.DesiredSize.Width, final.Height));
            x += part.DesiredSize.Width + gap;
        }
        return final;
    }
}
