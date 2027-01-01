using System.Windows;
using System.Windows.Media;

namespace Bloom.Ui;

/// How wide a part of a row wants to be, its margin with it, to decide what of the row steps back. Something shown or
/// hidden deep inside a part only marks what directly holds it, and the part itself answers with its last width until the
/// next layout pass: the marks are carried up to it first, so it answers for what it shows now.
internal static class NaturalWidth
{
    public static double Of(UIElement part)
    {
        CarryUp(part);
        part.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return part.DesiredSize.Width;
    }

    private static bool CarryUp(UIElement part)
    {
        if (part.Visibility == Visibility.Collapsed) return false; // it takes no room and stays marked
        bool changed = false;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(part); i++)
            if (VisualTreeHelper.GetChild(part, i) is UIElement child) changed |= CarryUp(child);
        if (changed) part.InvalidateMeasure();
        return !part.IsMeasureValid;
    }
}
