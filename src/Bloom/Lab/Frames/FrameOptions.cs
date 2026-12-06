using System.Windows.Media;

namespace Bloom.Lab;

/// What a render takes besides the device and the picture.
internal sealed record FrameOptions
{
    /// Width of the output in pixels; the height follows from the device.
    public int OutputWidth { get; init; } = 1600;

    public FrameFitMode Fit { get; init; } = FrameFitMode.Cover;

    /// Behind the device; null keeps the output transparent.
    public Color? Background { get; init; }

    /// Space round the device on every side, as a fraction of the device's width.
    public double Padding { get; init; } = 0.08;

    /// A soft shadow under the device (it needs padding to show: about 0.05 and more).
    public bool Shadow { get; init; } = true;

    /// What shows on the screen where no picture covers it.
    public Color ScreenFill { get; init; } = Color.FromRgb(0x10, 0x11, 0x14);

    /// The browser window's theme (other devices ignore it).
    public bool Dark { get; init; }

    /// The browser window's tab title and address; null shows a neutral placeholder.
    public string? BrowserTitle { get; init; }

    public string? BrowserAddress { get; init; }
}
