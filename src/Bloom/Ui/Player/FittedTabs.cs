using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Bloom.Ui;

/// The lists' names as wide as the list, or all of them a little smaller where their words need more than that.
internal sealed class FittedTabs : Decorator
{
    private readonly ScaleTransform small = new();

    /// `needs`: how wide the names are together at their own size.
    internal static double Scale(double needs, double room) => needs > room && needs > 0 ? Math.Max(0, room) / needs : 1;

    protected override Size MeasureOverride(Size constraint)
    {
        if (Child is not { } names) return default;
        names.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double needs = names.DesiredSize.Width;
        if (!double.IsFinite(constraint.Width)) return names.DesiredSize;
        double scale = Scale(needs, constraint.Width);
        small.ScaleX = small.ScaleY = scale;
        names.RenderTransform = scale < 1 ? small : Transform.Identity;
        double wide = Math.Max(needs, constraint.Width);
        names.Measure(new Size(wide, double.PositiveInfinity));
        return new Size(Math.Min(constraint.Width, wide), Math.Ceiling(names.DesiredSize.Height * scale));
    }

    protected override Size ArrangeOverride(Size arrangeSize)
    {
        if (Child is { } names) names.Arrange(new Rect(0, 0, Math.Max(names.DesiredSize.Width, arrangeSize.Width), names.DesiredSize.Height));
        return arrangeSize;
    }
}
