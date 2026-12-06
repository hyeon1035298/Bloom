using System;
using System.Windows;
using System.Windows.Media;

namespace Bloom.Lab;

/// The hardware of one device, laid out in points in the device's natural orientation with the origin at its top-left:
/// subclasses compute their geometry once in the constructor and draw it in two passes round the screen content.
internal abstract class FrameDesign
{
    /// The screen rectangle (what the picture is fitted to); distinct from the full bounds.
    public abstract Rect Screen { get; }

    /// The display's outline, the clip the picture is drawn through.
    public abstract Geometry ScreenOutline { get; }

    /// Everything the hardware covers (case, buttons, stand), its bounds include protruding parts.
    public abstract Geometry Silhouette { get; }

    /// Draws what lies under and round the screen: buttons, stand, case, glass.
    public abstract void DrawBody(DrawingContext dc, FrameOptions options);

    /// Draws what lies over the picture: camera cutouts, window borders.
    public abstract void DrawCutouts(DrawingContext dc, FrameOptions options);

    public static FrameDesign For(DeviceSpec spec) => spec.Kind switch
    {
        DeviceKind.Phone or DeviceKind.Tablet or DeviceKind.Watch => new HandheldFrameDesign(spec),
        DeviceKind.Laptop => new LaptopFrameDesign(spec),
        DeviceKind.Monitor => new MonitorFrameDesign(spec),
        DeviceKind.Browser => new BrowserFrameDesign(spec),
        _ => throw new ArgumentOutOfRangeException(nameof(spec)),
    };
}
