namespace Bloom.Lab;

/// One device a picture can be framed in: its screen in points (natural orientation: portrait for handhelds, landscape
/// for laptops, the monitor and the browser) and the hardware table its kind needs. `Name` is the plain device name,
/// `Label` the one to show (the browser window has no brand name, so it is translated).
internal sealed record DeviceSpec(string Id, string Name, DeviceKind Kind, double ScreenWidth, double ScreenHeight)
{
    public string? KoName { get; init; }

    public DeviceHandheld? Handheld { get; init; }

    public DeviceLaptop? Laptop { get; init; }

    public DeviceMonitor? Monitor { get; init; }

    public string Label => KoName is null ? Name : Tr(KoName, Name);

    /// Handhelds turn on their side; the rest are always shown the way they stand.
    public bool CanRotate => Kind is DeviceKind.Phone or DeviceKind.Tablet or DeviceKind.Watch;

    /// Screen width divided by height as shown.
    public double Ratio(bool landscape) => CanRotate && landscape ? ScreenHeight / ScreenWidth : ScreenWidth / ScreenHeight;
}
