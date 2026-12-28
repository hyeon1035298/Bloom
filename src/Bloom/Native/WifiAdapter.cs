using System;

namespace Bloom.Native;

internal enum WifiLink
{
    /// The adapter does not work now, mostly because its radio is off.
    Off,
    Disconnected,
    Connecting,
    Connected,
}

/// A Wi-Fi adapter. `Network`: the name of the network it is connected to, `Bars`: how well that is received, 0 to 5; both
/// null where it is on none or Windows does not say.
internal sealed record WifiAdapter(Guid Id, string Name, WifiLink Link, string? Network, int? Bars)
{
    /// Still on that network: Windows may have changed it since it was shown.
    public bool IsStill(WifiAdapter shown) => Id == shown.Id && Link == WifiLink.Connected && Network == shown.Network;
}
