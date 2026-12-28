using Bloom.Native;

namespace Bloom.App;

/// How the Wi-Fi or the Bluetooth stands, for its switch and the words beside it.
internal enum RadioStands
{
    /// Not read yet.
    Unknown,
    /// The PC has none.
    Missing,
    /// It is there and does not work.
    Broken,
    /// Off where an app cannot turn it on.
    Blocked,
    Off,
    On,
}

internal static class RadioStandsExtensions
{
    /// The words for it; for one that is on, a screen has more to say than that.
    public static string Words(this RadioStands stands) => stands switch
    {
        RadioStands.Unknown => PcWords.Checking,
        RadioStands.Missing => Tr("이 PC에서 사용 불가", "Not available on this PC"),
        RadioStands.Broken => Tr("어댑터가 작동하지 않음", "Adapter not working"),
        RadioStands.Blocked => Tr("PC 스위치나 드라이버로 꺼짐", "Turned off by a PC switch or driver"),
        RadioStands.Off => PcWords.Off,
        _ => PcWords.On,
    };

    /// Whether its switch does something.
    public static bool CanTurn(this RadioStands stands) => stands is RadioStands.Off or RadioStands.On;

    public static RadioStands Of(RadioState? radio) => radio switch
    {
        null => RadioStands.Unknown,
        RadioState.Missing => RadioStands.Missing,
        RadioState.Blocked => RadioStands.Blocked,
        RadioState.Off => RadioStands.Off,
        _ => RadioStands.On,
    };
}
