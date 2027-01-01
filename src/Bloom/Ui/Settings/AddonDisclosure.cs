using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Bloom.Ui;

/// Only the description and preview are folded. The switch, recovery actions, options and direct links stay live.
/// The content always measures at its natural size, so partially revealed text does not change lines.
internal sealed class AddonDisclosure : Decorator
{
    private readonly RotateTransform arrow = new();
    private double visible;

    public AddonDisclosure(FrameworkElement? glyph, UIElement content)
    {
        ClipToBounds = true;
        if (glyph is not null)
        {
            glyph.RenderTransformOrigin = new Point(0.5, 0.5);
            glyph.RenderTransform = arrow;
        }
        Child = content;
    }

    public void Show(double share)
    {
        visible = Math.Clamp(share, 0, 1);
        Visibility = visible == 0 ? Visibility.Collapsed : Visibility.Visible;
        Opacity = visible;
        arrow.Angle = 90 * visible;
        InvalidateMeasure();
    }

    protected override Size MeasureOverride(Size room)
    {
        Child.Measure(new Size(room.Width, double.PositiveInfinity));
        return new Size(Child.DesiredSize.Width, visible * Child.DesiredSize.Height);
    }

    protected override Size ArrangeOverride(Size size)
    {
        Child.Arrange(new Rect(0, 0, size.Width, Child.DesiredSize.Height));
        return size;
    }
}
