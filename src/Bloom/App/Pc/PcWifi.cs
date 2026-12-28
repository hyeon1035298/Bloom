using Bloom.Native;

namespace Bloom.App;

/// The Wi-Fi: its radio, and the adapter that is connected, else the first; null: none works.
internal sealed record PcWifi(RadioState Radio, WifiAdapter? Adapter)
{
    /// An adapter can be there without a radio, as in a virtual PC, and a radio without an adapter that works.
    public RadioStands Stands => (Radio, Adapter) switch
    {
        (RadioState.Blocked, _) => RadioStands.Blocked,
        (RadioState.Off, _) => RadioStands.Off,
        (RadioState.Missing, null) => RadioStands.Missing,
        (_, null) => RadioStands.Broken,
        (RadioState.Missing, { Link: WifiLink.Off }) => RadioStands.Off,
        _ => RadioStands.On,
    };

    /// The name of the network it is on; null: none.
    public string? Network => Adapter is { Link: WifiLink.Connected } on ? on.Network : null;
}
