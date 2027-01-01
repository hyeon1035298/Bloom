using System;
using System.Windows;
using System.Windows.Controls;
using Bloom.Core;

namespace Bloom.Ui;

/// Places the rows that take the keys, in their order. Each place is in the block's word coordinates; the plane of a
/// row reaches a little past the words. A child may be a whole strip above the rows, such as the seven days.
internal sealed class DayRows(HomeSpot at, Func<int, Rect> place) : Panel
{
    public const double Out = 8, HalfGap = HomeSpot.Side + HomeGrid.Gap / 2;
    public const double Split = 580; // inner width, independent of the outer plate padding

    public static Rect Line(double x, double y, double wide, double height = HomeGrid.Module) =>
        new(x - Out, y, Math.Max(0, wide + 2 * Out), height);

    protected override Size MeasureOverride(Size available)
    {
        double bottom = 0;
        for (int i = 0; i < InternalChildren.Count; i++)
        {
            var box = place(i);
            var child = InternalChildren[i];
            child.Measure(new Size(box.Width, double.PositiveInfinity));
            bottom = Math.Max(bottom, box.Y + child.DesiredSize.Height);
        }
        return new Size(at.Inner + 2 * LauncherSpace.RowPad, bottom);
    }

    protected override Size ArrangeOverride(Size final)
    {
        for (int i = 0; i < InternalChildren.Count; i++)
        {
            var box = place(i);
            box.Offset(LauncherSpace.RowPad, 0);
            InternalChildren[i].Arrange(box);
        }
        return final;
    }
}
