namespace Bloom.Native;

/// The switch of the Wi-Fi or the Bluetooth radio.
internal enum RadioState
{
    /// The PC has no such radio.
    Missing,
    On,
    Off,
    /// Off where an app cannot turn it on: by a key of the PC, its firmware or its driver.
    Blocked,
}
