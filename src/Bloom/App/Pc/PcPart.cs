using System;
using System.Collections.Generic;
using System.Linq;

namespace Bloom.App;

/// How a part stands with others on the home.
internal enum PcPartShape
{
    /// A row over the whole width.
    Row,
    /// Upright lines beside those of others.
    Fader,
    /// A quick key beside others.
    Key,
    /// Something wide, under all of these.
    Wide,
}

/// One of the parts the system window and the home can show, each put in and taken out by itself. `Key`: what it is stored
/// by. `Wants`: what it shows of the PC.
internal sealed record PcPart(string Key, char Glyph, PcPartShape Shape, params PcWant[] Wants)
{
    public static readonly PcPart
        Wifi = new("wifi", '\uE701', PcPartShape.Row, PcWant.Wifi),
        Bluetooth = new("bluetooth", '\uE702', PcPartShape.Row, PcWant.Bluetooth),
        Output = new("output", '\uE7F5', PcPartShape.Row, PcWant.Sound),
        Volume = new("volume", '\uE767', PcPartShape.Fader, PcWant.Sound),
        /// One line for each monitor that lets itself be set.
        Brightness = new("brightness", '\uE706', PcPartShape.Fader, PcWant.Screens),
        Microphone = new("microphone", '\uE720', PcPartShape.Row, PcWant.Sound),
        DarkMode = new("darkMode", '\uE793', PcPartShape.Key, PcWant.DarkMode),
        ScreenOff = new("screenOff", '\uE7F4', PcPartShape.Key),
        Capture = new("capture", '\uE722', PcPartShape.Key),
        MicrophoneVolume = new("microphoneVolume", '\uE720', PcPartShape.Fader, PcWant.Sound),
        NightLight = new("nightLight", '\uF08C', PcPartShape.Key, PcWant.NightLight),
        DoNotDisturb = new("doNotDisturb", '\uE708', PcPartShape.Key, PcWant.DoNotDisturb),
        Mixer = new("mixer", '\uE9E9', PcPartShape.Wide, PcWant.Mixer),
        Load = new("load", '\uE950', PcPartShape.Wide, PcWant.Load),
        Storage = new("storage", '\uEDA2', PcPartShape.Wide, PcWant.Drives),
        /// Of the PC and of its Bluetooth devices.
        Battery = new("battery", '\uE83F', PcPartShape.Wide, PcWant.Battery, PcWant.Bluetooth),
        NetworkSpeed = new("networkSpeed", '\uEC4A', PcPartShape.Wide, PcWant.Traffic),
        Power = new("power", '\uE7E8', PcPartShape.Wide, PcWant.Power);

    /// In the order a list of all of them shows.
    public static readonly IReadOnlyList<PcPart> All =
        [Wifi, Bluetooth, Output, Volume, Brightness, Microphone, DarkMode, ScreenOff, Capture, MicrophoneVolume, NightLight, DoNotDisturb, Mixer, Load, Storage, Battery, NetworkSpeed, Power];

    /// The system window's until the user changes them.
    public static readonly IReadOnlyList<PcPart> Usual = [.. All.Take(9)];

    private const string HomePrefix = "system.";

    /// The key of the home's block that is this part.
    public string HomeKey => HomePrefix + Key;

    public string Name => Key switch
    {
        "wifi" => Tr("Wi-Fi", "Wi-Fi"),
        "bluetooth" => Tr("블루투스", "Bluetooth"),
        "output" => Tr("소리", "Sound"),
        "volume" => Tr("볼륨", "Volume"),
        "brightness" => Tr("밝기", "Brightness"),
        "microphone" => Tr("마이크", "Microphone"),
        "darkMode" => Tr("다크 모드", "Dark Mode"),
        "screenOff" => Tr("화면 끄기", "Display off"),
        "capture" => Tr("캡처", "Capture"),
        "microphoneVolume" => Tr("마이크 볼륨", "Microphone volume"),
        "nightLight" => Tr("야간 모드", "Night light"),
        "doNotDisturb" => Tr("방해 금지", "Do Not Disturb"),
        "mixer" => Tr("믹서", "Mixer"),
        "load" => Tr("CPU와 메모리", "CPU and memory"),
        "storage" => Tr("저장소", "Storage"),
        "battery" => Tr("기기 배터리", "Device battery"),
        "networkSpeed" => Tr("네트워크 속도", "Network speed"),
        _ => Tr("전원", "Power"),
    };

    public static PcPart? Of(string key) => All.FirstOrDefault(p => p.Key == key);

    /// The part that is the home's block `key`; null: another block's.
    public static PcPart? OnHome(string? key) => key is not null && key.StartsWith(HomePrefix, StringComparison.Ordinal) ? Of(key[HomePrefix.Length..]) : null;

    /// The parts of a stored list (Settings.SystemParts), in its order, each once. Null, for a list nobody changed, is the
    /// usual ones; an empty list is none. A key of a newer Bloom is passed over.
    public static List<PcPart> Shown(IReadOnlyList<string>? stored) => stored is null ? [.. Usual] : [.. stored.Select(Of).OfType<PcPart>().Distinct()];

    /// The list to store with this part put in at the end or taken out. Keys this Bloom does not know stay where they are.
    public List<string> Turned(IReadOnlyList<string>? stored, bool on)
    {
        var keys = (stored ?? [.. Usual.Select(p => p.Key)]).ToList();
        if (!on) keys.RemoveAll(k => k == Key);
        else if (!keys.Contains(Key)) keys.Add(Key);
        return keys;
    }

    /// There is one of each: by reference, whatever `Wants` holds.
    public bool Equals(PcPart? other) => ReferenceEquals(this, other);

    public override int GetHashCode() => Key.GetHashCode(StringComparison.Ordinal);
}
