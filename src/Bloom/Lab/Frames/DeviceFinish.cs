using System.Windows.Media;

namespace Bloom.Lab;

/// The two tones a case's metal shades between, lit corner first. Restrained: no logos, no texture.
internal sealed record DeviceFinish(Color Light, Color Dark)
{
    /// Dark graphite metal (phones, watches).
    public static DeviceFinish Graphite { get; } = new(Color.FromRgb(0x4B, 0x4C, 0x51), Color.FromRgb(0x1B, 0x1C, 0x1F));

    /// Light aluminium (tablets, laptops, the monitor).
    public static DeviceFinish Silver { get; } = new(Color.FromRgb(0xDD, 0xDE, 0xE2), Color.FromRgb(0xA3, 0xA5, 0xAB));
}
