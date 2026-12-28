using System;
using Bloom.Native;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.App;

/// The icons of what the system parts and pages list, in Segoe Fluent Icons.
internal static class PcGlyphs
{
    /// A sound device of which nothing is known yet.
    public const char Speaker = '\uE7F5';

    private const char Unknown = '\uE772', Headphones = '\uE7F6', Mouse = '\uE962', Game = '\uE7FC', Phone = '\uE8EA';

    /// A sound device, which only its name tells anything of.
    public static char Of(SystemControl.AudioDevice device) => Sound(device.Name, device.Bluetooth ? PcPart.Bluetooth.Glyph : Speaker);

    /// By what Windows takes it for, else by its name.
    public static char Of(BluetoothDevice device)
    {
        bool Is(string word) => device.Category.Contains(word, StringComparison.OrdinalIgnoreCase);
        return Is("headphone") || Is("headset") ? Headphones
            : Is("mouse") ? Mouse
            : Is("keyboard") ? G.Keyboard
            : Is("gam") ? Game
            : Is("phone") ? Phone
            : Is("audio") ? Sound(device.Name, Speaker)
            : PcPart.Bluetooth.Glyph;
    }

    /// How well it is received.
    public static char Of(WifiNetwork network) => network.Signal switch
    {
        >= 75 => '\uE701',
        >= 50 => '\uE874',
        >= 25 => '\uE873',
        _ => '\uE872',
    };

    private static char Sound(string name, char other) => DeviceRow.Glyph(name) is var glyph && glyph == Unknown ? other : glyph;
}
