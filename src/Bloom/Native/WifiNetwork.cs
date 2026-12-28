using System;
using System.Collections.Generic;

namespace Bloom.Native;

/// A Wi-Fi network in reach. `Ssid` is its name as it is on the air, in hex: bytes, not always text. `Name` is "" for one
/// that hides its name. `Signal`: 0 to 100. `Profile`: Windows' stored connection to it, which needs no password any more.
internal sealed record WifiNetwork(string Ssid, string Name, WifiSecurity Security, int Signal, string? Profile, bool Connected)
{
    /// The same network in another reading.
    public bool Is(WifiNetwork other) => Ssid == other.Ssid && Security == other.Security;

    /// Only Windows' own window can join it the first time (a company's sign-in, or the old WEP and WPA).
    public bool NeedsWindows => Security == WifiSecurity.Other && Profile is null;

    /// Windows lists a network once as it is on the air and once more for each stored connection to it: here each is there
    /// once, the connected one first, then the strongest.
    internal static List<WifiNetwork> Merged(IEnumerable<WifiNetwork> entries)
    {
        var networks = new List<WifiNetwork>();
        foreach (var entry in entries)
        {
            int at = networks.FindIndex(n => n.Is(entry));
            if (at < 0)
            {
                networks.Add(entry);
                continue;
            }
            var known = networks[at];
            networks[at] = known with
            {
                Signal = Math.Max(known.Signal, entry.Signal),
                // of several stored connections the one in use counts
                Profile = known.Profile is null || entry.Connected ? entry.Profile ?? known.Profile : known.Profile,
                Connected = known.Connected || entry.Connected,
            };
        }
        // equal ones stay as Windows has them
        return [.. System.Linq.Enumerable.OrderByDescending(networks, n => (n.Connected, n.Signal))];
    }
}
