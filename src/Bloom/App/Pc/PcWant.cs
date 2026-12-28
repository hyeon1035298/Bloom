namespace Bloom.App;

/// Something of the PC that a screen shows (PcState.Want).
internal enum PcWant
{
    /// The volumes and the devices.
    Sound,
    /// The programs in the mixer, and what Sound has.
    Mixer,
    /// How loud the microphone is, as far as a program has it open, and what Sound has.
    Level,
    /// The same with the microphone opened for it. Windows shows its microphone sign in the taskbar meanwhile.
    Listen,
    Wifi,
    /// The networks in reach, looked for again and again, and what Wifi has.
    Networks,
    Bluetooth,
    /// Devices in pairing mode, for half a minute from each PcState.Search, and what Bluetooth has.
    Search,
    Screens,
    DarkMode,
    NightLight,
    DoNotDisturb,
    /// CPU and memory.
    Load,
    Drives,
    /// The PC's own.
    Battery,
    Traffic,
    /// Which ways of turning it off the PC has.
    Power,
}
