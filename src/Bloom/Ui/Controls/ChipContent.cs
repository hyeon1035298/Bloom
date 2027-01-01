using System;
using System.Windows;
using System.Windows.Controls;

namespace Bloom.Ui;

/// What stands on a chip, side by side: its icon, a name and what belongs to it (PickChip's thinking level and arrow).
/// Short of room the name alone gives way and ends in an ellipsis. ChipLine shares its room out between the names of
/// its chips by what each of them wants.
internal sealed class ChipContent : Panel
{
    /// Less than this is the rounding of the sizes around it, not a lack of room: a name that fits stays whole.
    private const double Rounding = 0.01;

    /// The part that gives way, one of the children.
    public FrameworkElement? Yields { get; set; }

    /// That part's width where there is room for all of it.
    public double Wants { get; private set; }

    protected override Size MeasureOverride(Size availableSize)
    {
        double wide = 0, tall = 0;
        foreach (UIElement part in InternalChildren)
        {
            part.Measure(new Size(double.PositiveInfinity, availableSize.Height));
            wide += part.DesiredSize.Width;
            tall = Math.Max(tall, part.DesiredSize.Height);
        }
        Wants = Yields?.DesiredSize.Width ?? 0;
        if (Yields is null || wide <= availableSize.Width + Rounding) return new Size(wide, tall);
        double others = wide - Wants;
        Yields.Measure(new Size(Math.Max(0, availableSize.Width - others), availableSize.Height));
        return new Size(others + Yields.DesiredSize.Width, tall);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double x = 0;
        foreach (UIElement part in InternalChildren)
        {
            double height = Math.Max(finalSize.Height, part.DesiredSize.Height);
            part.Arrange(new Rect(x, (finalSize.Height - height) / 2, part.DesiredSize.Width, height));
            x += part.DesiredSize.Width;
        }
        return finalSize;
    }
}
