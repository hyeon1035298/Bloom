using System;
using System.Collections.Generic;

namespace Bloom.Native;

/// A Bluetooth device. `Id` is that of one side of it: a device that speaks both kinds of Bluetooth, the classic and the low
/// energy one, is two to Windows, which only `Container` joins (null: Windows does not say). `Category` is what Windows takes
/// it for ("Audio.Headphone", "Input.Mouse"), "" where it cannot say. `Battery`: 0 to 100, only of a connected device that
/// tells it, which many do not.
internal sealed record BluetoothDevice(string Id, Guid? Container, string Name, string Category, bool Connected, int? Battery = null)
{
    /// Whether they are one device, or two sides of one.
    public bool Is(BluetoothDevice other) => Id == other.Id || Container is not null && Container == other.Container;

    /// Each device once, by its connected side; the connected ones first, then by name.
    internal static List<BluetoothDevice> OneEach(IEnumerable<BluetoothDevice> sides)
    {
        var devices = new List<BluetoothDevice>();
        foreach (var side in sides)
        {
            int at = devices.FindIndex(d => d.Is(side));
            if (at < 0) devices.Add(side);
            else if (side.Connected && !devices[at].Connected) devices[at] = side;
        }
        devices.Sort((a, b) => a.Connected != b.Connected ? b.Connected.CompareTo(a.Connected) : string.Compare(a.Name, b.Name, StringComparison.CurrentCulture));
        return devices;
    }
}
