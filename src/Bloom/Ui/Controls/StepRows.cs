using System;
using System.Windows;
using System.Windows.Controls;

namespace Bloom.Ui;

/// Buttons in a narrow card. Fill from the main button back, so it stays at the right end with the step before it.
/// Plain actions without a main one start at the left.
internal sealed class StepRows(bool right) : Panel
{
    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (UIElement button in InternalChildren) button.Measure(availableSize);
        return Fit(availableSize, false);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        Fit(finalSize, true);
        return finalSize;
    }

    private Size Fit(Size room, bool arrange)
    {
        double used = 0, widest = 0, above = 0, height = 0;
        for (int i = 0; i < InternalChildren.Count; i++)
        {
            var button = InternalChildren[right ? InternalChildren.Count - 1 - i : i];
            if (button.Visibility == Visibility.Collapsed) continue;
            var size = button.DesiredSize;
            if (used > 0 && used + ActionButton.Gap + size.Width > room.Width)
            {
                above += height + ActionButton.Gap;
                used = height = 0;
            }
            if (used > 0) used += ActionButton.Gap;
            if (arrange)
            {
                double x = right ? room.Width - used - size.Width : used;
                double y = right ? room.Height - above - size.Height : above;
                button.Arrange(new Rect(new Point(x, y), size));
            }
            used += size.Width;
            widest = Math.Max(used, widest);
            height = Math.Max(size.Height, height);
        }
        return new Size(widest, above + height);
    }
}
