using System;

namespace Bloom.App;

/// A part that is a quick key, as it stands now. `Help`: what its name leaves out. `Off`: there is nothing to press.
internal sealed record PcKey(bool Lit = false, string? Help = null, bool Off = false)
{
    /// Null: the part is no key there. `home`: on the home, where the microphone is a row (PcRow).
    public static PcKey? Of(PcPart part, PcState pc, bool home)
    {
        string windows = Tr("Windows 설정에서 켜고 끕니다", "Turn on or off in Windows Settings");
        if (part == PcPart.Microphone) return home ? null : Microphone(pc.Microphone);
        if (part == PcPart.DarkMode) return pc.DarkMode is { } dark ? new PcKey(dark, dark ? PcWords.On : PcWords.Off) : new PcKey();
        if (part == PcPart.ScreenOff) return new PcKey(Help: Tr("키나 마우스로 다시 켭니다", "A key or the mouse wakes it"));
        if (part == PcPart.Capture) return new PcKey();
        if (part == PcPart.NightLight) return new PcKey(pc.NightLight.Value == true, windows);
        return part == PcPart.DoNotDisturb ? new PcKey(pc.DoNotDisturb.Value == true, windows) : null;
    }

    private static PcKey Microphone(PcValue<Native.SoundVolume> now) => now.Value is { } volume
        ? new PcKey(!volume.Muted, volume.Muted ? PcWords.Off : PcWords.On)
        : new PcKey(Help: now.IsRead ? PcWords.NoMicrophone : null, Off: true);

    /// Does what a press on the key asks for. `run`: runs one of Bloom's own commands.
    public static void Press(PcPart part, PcState pc, Action<string> run)
    {
        if (part == PcPart.Microphone && pc.Microphone.Value is { } volume) pc.Mute(Knob.Microphone, !volume.Muted);
        else if (part == PcPart.DarkMode && pc.DarkMode is { } dark) pc.SetDarkMode(!dark);
        else if (part == PcPart.ScreenOff) pc.DisplayOff();
        else if (part == PcPart.Capture) run("cmd:capture");
        else if (part == PcPart.NightLight) pc.OpenSettings(WindowsPage.NightLight);
        else if (part == PcPart.DoNotDisturb) pc.OpenSettings(WindowsPage.DoNotDisturb);
    }
}
