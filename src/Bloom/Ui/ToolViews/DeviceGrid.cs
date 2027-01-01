using System;
using System.Windows;
using System.Windows.Controls;

namespace Bloom.Ui;

/// The output devices on their sheet: two side by side where their names have room, line by line in the keyboard's order.
/// The one in use lies on a plane of its own, so no hairline parts them.
internal sealed class DeviceGrid : Panel
{
    /// The least a device beside another is wide, and the room between two.
    private const double Least = 170, Gap = 2;

    private int Across(double width) => InternalChildren.Count > 1 && width >= 2 * Least + Gap ? 2 : 1;

    private static double Cell(double width, int across) => Math.Max(0, (width - (across - 1) * Gap) / across);

    private double Line(int first, int across)
    {
        double high = 0;
        for (int i = first; i < Math.Min(first + across, InternalChildren.Count); i++) high = Math.Max(high, InternalChildren[i].DesiredSize.Height);
        return high;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        int across = Across(availableSize.Width);
        double cell = Cell(availableSize.Width, across), high = 0;
        foreach (UIElement device in InternalChildren) device.Measure(new Size(cell, double.PositiveInfinity));
        for (int i = 0; i < InternalChildren.Count; i += across) high += (i > 0 ? Gap : 0) + Line(i, across);
        return new Size(availableSize.Width, high);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        int across = Across(finalSize.Width);
        double cell = Cell(finalSize.Width, across), y = 0;
        for (int i = 0; i < InternalChildren.Count; i += across)
        {
            double high = Line(i, across);
            for (int k = i; k < Math.Min(i + across, InternalChildren.Count); k++) InternalChildren[k].Arrange(new Rect((k - i) * (cell + Gap), y, cell, high));
            y += high + Gap;
        }
        return finalSize;
    }
}
