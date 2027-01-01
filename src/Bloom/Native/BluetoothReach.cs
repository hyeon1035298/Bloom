using System.Collections.Generic;
using System.Linq;

namespace Bloom.Native;

/// What a search has heard: a device of both kinds of Bluetooth is heard once for each side, and listed once.
internal sealed class BluetoothReach
{
    private readonly List<(BluetoothDevice Device, bool Classic)> sides = [];

    /// A side was heard, or more became known of it.
    public void Here(BluetoothDevice device, bool classic)
    {
        int at = sides.FindIndex(s => s.Device.Id == device.Id);
        if (at < 0) sides.Add((device, classic));
        else sides[at] = (device, classic);
    }

    /// A side is out of reach again.
    public void Gone(string id) => sides.RemoveAll(s => s.Device.Id == id);

    /// The devices in the order they were heard, each by the side it is listed and paired by: the classic one, as sound mostly
    /// needs it. One without a name is not in pairing mode, or its name is still on its way.
    public List<BluetoothDevice> Shown()
    {
        var shown = new List<(BluetoothDevice Device, bool Classic)>();
        foreach (var side in sides.Where(s => s.Device.Name.Length > 0))
        {
            int at = shown.FindIndex(s => s.Device.Is(side.Device));
            if (at < 0) shown.Add(side);
            else if (side.Classic && !shown[at].Classic) shown[at] = side;
        }
        return shown.ConvertAll(s => s.Device);
    }
}
