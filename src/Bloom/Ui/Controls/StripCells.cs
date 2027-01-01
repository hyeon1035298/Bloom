using System;
using System.Windows;
using System.Windows.Controls;

namespace Bloom.Ui;

/// One group of a strip's icons (FavStrip): cells of one size in lines from the left, as many on each as the strip's plan
/// says (StripPlan).
internal sealed class StripCells(double high) : Panel
{
    /// Between two lines of cells.
    public const double LineGap = 2;

    private int across = 1;
    private double wide;

    /// `on` cells on a line, each `cell` wide; true where that is not how they lay before.
    public bool Lay(int on, double cell)
    {
        if (on == across && cell.Equals(wide)) return false;
        (across, wide) = (Math.Max(1, on), cell);
        InvalidateMeasure();
        return true;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (UIElement cell in InternalChildren) cell.Measure(new Size(wide, high));
        int count = InternalChildren.Count, lines = StripPlan.LinesOf(count, across);
        return new Size(Math.Min(count, across) * wide, Math.Max(0, lines * (high + LineGap) - LineGap));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        for (int i = 0; i < InternalChildren.Count; i++)
            InternalChildren[i].Arrange(new Rect(i % across * wide, i / across * (high + LineGap), wide, high));
        return finalSize;
    }
}
