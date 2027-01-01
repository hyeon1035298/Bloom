using System.Windows;
using System.Windows.Media;

namespace Bloom.Ui;

/// A hairline of the lab: across a column between its sections, or upright between two parts of a line.
internal static class StudioRule
{
    public static SolidColorBrush Ink => Theme.P.Line;

    public static PartLine Across(Thickness margin = default) => new() { Margin = margin, SnapsToDevicePixels = true };

    public static PartLine Upright(double height, Thickness margin = default) =>
        new(upright: true) { Height = height, Margin = margin, VerticalAlignment = VerticalAlignment.Center };
}
