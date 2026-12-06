using System.Windows;
using System.Windows.Media;
using System.Windows.Shapes;
using Bloom.Lab;

namespace Bloom.Ui;

/// A device's small outline for the list: the proportions of what it is (a tall phone, a squarer tablet, a laptop with its base, a
/// monitor on its stand, a watch, a window with a bar), drawn in the text colour with a hairline stroke.
internal static class FramesDeviceIcon
{
    private const double Box = 20, Stroke = 1.3, Corner = 2.5;

    public static FrameworkElement Of(DeviceSpec d, Brush ink)
    {
        var shape = new Path
        {
            Data = Outline(d.Kind),
            Stroke = ink,
            StrokeThickness = Stroke,
            StrokeLineJoin = PenLineJoin.Round,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            Width = Box,
            Height = Box,
            Stretch = Stretch.None,
        };
        return shape;
    }

    private static Geometry Outline(DeviceKind kind)
    {
        var g = new GeometryGroup();
        switch (kind)
        {
            case DeviceKind.Phone:
                g.Children.Add(Round(6.5, 2, 7, 16, Corner));
                break;
            case DeviceKind.Tablet:
                g.Children.Add(Round(4, 2.5, 12, 15, Corner));
                break;
            case DeviceKind.Laptop:
                g.Children.Add(Round(3.5, 4.5, 13, 8.5, 1.5));
                g.Children.Add(new LineGeometry(new Point(1.5, 15.5), new Point(18.5, 15.5)));
                break;
            case DeviceKind.Monitor:
                g.Children.Add(Round(2.5, 3, 15, 10, 1.5));
                g.Children.Add(new LineGeometry(new Point(10, 13), new Point(10, 16.5)));
                g.Children.Add(new LineGeometry(new Point(6.5, 17), new Point(13.5, 17)));
                break;
            case DeviceKind.Watch:
                g.Children.Add(Round(5.5, 5, 9, 10, 3));
                g.Children.Add(new LineGeometry(new Point(7.5, 5), new Point(8, 2.5)));
                g.Children.Add(new LineGeometry(new Point(12.5, 5), new Point(12, 2.5)));
                g.Children.Add(new LineGeometry(new Point(7.5, 15), new Point(8, 17.5)));
                g.Children.Add(new LineGeometry(new Point(12.5, 15), new Point(12, 17.5)));
                break;
            default:
                g.Children.Add(Round(2.5, 3.5, 15, 13, 2));
                g.Children.Add(new LineGeometry(new Point(2.5, 7), new Point(17.5, 7)));
                break;
        }
        g.Freeze();
        return g;
    }

    private static Geometry Round(double x, double y, double w, double h, double r) => new RectangleGeometry(new Rect(x, y, w, h), r, r);
}
