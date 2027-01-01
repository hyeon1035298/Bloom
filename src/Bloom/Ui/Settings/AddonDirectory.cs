using System;
using System.Windows;
using System.Windows.Controls;

namespace Bloom.Ui;

/// Directory entries in reading order. A repair or report belongs to its own entry and can make that pair
/// taller, without stretching the icon or the other entries. A resize only reflows the existing controls.
internal sealed class AddonDirectory : Panel
{
    private const double Least = 316, Gap = 32;
    private int columns;

    protected override Size MeasureOverride(Size room)
    {
        columns = room.Width >= 2 * Least + Gap ? 2 : 1;
        var cell = new Size(Column(room.Width), double.PositiveInfinity);
        double height = 0, widest = 0;
        for (int i = 0; i < InternalChildren.Count; i += columns)
        {
            double line = 0;
            for (int j = i; j < Math.Min(i + columns, InternalChildren.Count); j++)
            {
                var entry = InternalChildren[j];
                entry.Measure(cell);
                line = Math.Max(line, entry.DesiredSize.Height);
                widest = Math.Max(widest, entry.DesiredSize.Width);
            }
            height += line;
        }
        return new Size(double.IsFinite(room.Width) ? room.Width : columns * widest + (columns - 1) * Gap, height);
    }

    private double Column(double width) => columns == 1 ? width : Math.Max(0, (width - Gap) / 2);

    protected override Size ArrangeOverride(Size size)
    {
        double width = Column(size.Width), y = 0;
        for (int i = 0; i < InternalChildren.Count; i += columns)
        {
            double line = 0;
            for (int j = i; j < Math.Min(i + columns, InternalChildren.Count); j++)
            {
                var entry = InternalChildren[j];
                entry.Arrange(new Rect((j - i) * (width + Gap), y, width, entry.DesiredSize.Height));
                line = Math.Max(line, entry.DesiredSize.Height);
            }
            y += line;
        }
        return size;
    }
}
