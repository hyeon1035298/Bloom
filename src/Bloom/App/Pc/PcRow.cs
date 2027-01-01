using System.Collections.Generic;
using System.Linq;
using Bloom.Native;

namespace Bloom.App;

/// A part that is a row, or on the home anything pressed, as it stands now. `Lit`: it is on. `Switch`: how its switch
/// stands; null: it has none that does something. `Off`: there is nothing to press. `Help`: what its words leave out.
internal sealed record PcRow(char Glyph, string Title, string Words, bool Lit = false, bool? Switch = null, bool Off = false, string? Help = null)
{
    /// Null: the part is no row there. `home`: on the home, where what is a quick key in the system window (PcKey) is one
    /// too, the output is told by its name, and the batteries of the Bluetooth devices are told, which the window has a page
    /// for.
    public static PcRow? Of(PcPart part, PcState pc, bool home) =>
        part == PcPart.Wifi ? Radio(part, pc.WifiStands, Wifi(pc))
        : part == PcPart.Bluetooth ? Radio(part, pc.BluetoothStands, Bluetooth(pc.BluetoothStands, pc.PairedDevices, batteries: home))
        : part == PcPart.Output ? home ? OutputInUse(pc) : Output(pc)
        : !home ? null
        : part == PcPart.Microphone ? Microphone(pc)
        : Key(part, pc);

    /// Turns the switch of such a part.
    public static void Turn(PcPart part, PcState pc, bool on)
    {
        if (part == PcPart.Wifi) pc.SetWifi(on);
        else if (part == PcPart.Bluetooth) pc.SetBluetooth(on);
        else if (part == PcPart.Microphone) pc.Mute(Knob.Microphone, !on);
        else if (part == PcPart.DarkMode) pc.SetDarkMode(on);
    }

    private static PcRow Radio(PcPart part, RadioStands stands, string words) =>
        new(part.Glyph, part.Name, words, stands == RadioStands.On, stands.CanTurn() ? stands == RadioStands.On : null);

    private static string Wifi(PcState pc) => pc.WifiStands is not RadioStands.On and var stands ? stands.Words() : pc.Wifi?.Adapter switch
    {
        { Link: WifiLink.Connected, Network: { } name } => name,
        { Link: WifiLink.Connected } => Tr("연결됨", "Connected"),
        { Link: WifiLink.Connecting } => Tr("연결 중…", "Connecting…"),
        _ => PcWords.NotConnected,
    };

    /// The device that is connected, or how many are. `batteries`: the levels they tell follow.
    internal static string Bluetooth(RadioStands stands, IReadOnlyList<BluetoothDevice>? paired, bool batteries)
    {
        if (stands != RadioStands.On) return stands.Words();
        if (paired is null) return PcWords.Checking;
        var connected = paired.Where(d => d.Connected).ToList();
        string[] levels = batteries ? [.. connected.Where(d => d.Battery is not null).Select(d => $"{d.Battery}%")] : [];
        string words = connected switch
        {
            [] => Tr("연결된 기기 없음", "No devices connected"),
            [var one] => one.Name,
            // the levels say that they are connected
            _ when levels.Length > 0 => Tr($"기기 {connected.Count}대", $"{connected.Count} devices"),
            _ => Tr($"기기 {connected.Count}대 연결됨", $"{connected.Count} devices connected"),
        };
        return string.Join(", ", [words, .. levels]);
    }

    private static PcRow Output(PcState pc)
    {
        var device = pc.DefaultOutput;
        return new PcRow(device is null ? PcPart.Output.Glyph : PcGlyphs.Of(device), PcPart.Output.Name, pc.Outputs is null ? PcWords.Checking : device?.Name ?? PcWords.NoOutput);
    }

    /// By what it is (스피커, 헤드폰), its whole name in the tooltip.
    private static PcRow OutputInUse(PcState pc) => pc.DefaultOutput is { } device
        ? new PcRow(PcGlyphs.Of(device), device.Parts.What, Tr("출력", "Output"), Help: device.Name)
        : Output(pc);

    private static PcRow Microphone(PcState pc)
    {
        var (now, part) = (pc.Microphone, PcPart.Microphone);
        if (now.Value is not { } volume) return new PcRow(part.Glyph, part.Name, now.IsRead ? PcWords.NoMicrophone : PcWords.Checking, Off: true);
        return new PcRow(part.Glyph, part.Name, PcWords.Stands(!volume.Muted), !volume.Muted, !volume.Muted, Help: pc.DefaultMicrophone?.Name);
    }

    /// How a quick key stands, where that is something to say.
    private static PcRow? Key(PcPart part, PcState pc)
    {
        if (PcKey.Of(part, pc, home: true) is not { } key) return null;
        if (part == PcPart.DarkMode) return new PcRow(part.Glyph, part.Name, key.Help ?? PcWords.Checking, key.Lit, pc.DarkMode);
        bool? on = part == PcPart.NightLight ? pc.NightLight.Value : part == PcPart.DoNotDisturb ? pc.DoNotDisturb.Value : null;
        return new PcRow(part.Glyph, part.Name, on is { } known ? PcWords.Stands(known) : "", key.Lit, Off: key.Off, Help: key.Help);
    }
}
