using System.Collections.Generic;
using System.Linq;
using Bloom.Native;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.App;

/// An upright line of the system window or the home, as it stands now: a volume or a monitor's brightness. `Short`: its
/// name where it stands beside others. `Percent` null: there is nothing to set, and `Help` says why once that is known.
/// `Mutes`: its icon turns the sound off and on. `Exe`: the program whose icon it has (Ui\Icons) in the place of its glyph.
internal sealed record PcFader(Knob Knob, string Name, string Short, char Glyph, double? Percent, bool Muted = false, bool Mutes = false, string? Help = null, string? Exe = null)
{
    /// Those of a part, one for each monitor; empty: it has none.
    public static List<PcFader> Of(PcPart part, PcState pc) =>
        part == PcPart.Volume ? [Sound(part, part.Name, Knob.Output, pc.Output, PcWords.NoOutput)]
        : part == PcPart.MicrophoneVolume ? [Sound(part, PcPart.Microphone.Name, Knob.Microphone, pc.Microphone, PcWords.NoMicrophone)]
        : part == PcPart.Brightness ? Brightness(pc.Screens)
        : [];

    /// Those of the mixer: the volume of everything, then each program's.
    public static List<PcFader> Mixer(PcState pc) =>
        [Sound(PcPart.Volume, Tr("전체", "All"), Knob.Output, pc.Output, PcWords.NoOutput), .. (pc.Mixer ?? []).Select(Of)];

    /// Moves all of `faders` as far as the volume's step goes, `steps` times up or down; false where none has a value.
    public static bool Step(IReadOnlyList<PcFader> faders, PcState pc, int steps)
    {
        bool any = false;
        foreach (var fader in faders)
        {
            if (fader.Percent is not { } percent) continue;
            pc.Set(fader.Knob, percent + steps * VolumeLevel.Step); // held between 0 and 100 there
            any = true;
        }
        return any;
    }

    private static PcFader Of(MixerApp app)
    {
        string name = app.SystemSounds ? Tr("시스템 소리", "System sounds") : app.Name.Length > 0 ? app.Name : Tr("이름 없는 앱", "Unnamed app");
        return new PcFader(Knob.Of(app), name, name, app.SystemSounds ? G.Screen : G.Page, app.Percent, app.Muted, Mutes: true, Exe: app.Exe);
    }

    private static PcFader Sound(PcPart part, string brief, Knob knob, PcValue<SoundVolume> now, string none) =>
        new(knob, part.Name, brief, part.Glyph, now.Value?.Percent, now.Value is { Muted: true }, Mutes: true, now.IsMissing ? none : null);

    internal static List<PcFader> Brightness(IReadOnlyList<PcScreen>? screens)
    {
        var part = PcPart.Brightness;
        if (screens is not { Count: > 0 })
            return [new PcFader(new Knob(KnobKind.Screen), part.Name, part.Name, part.Glyph, null, Help: screens is null ? null : Tr("밝기를 조절할 수 있는 모니터가 없습니다", "No monitor with adjustable brightness"))];
        return [.. screens.Select(screen =>
        {
            string monitor = screen.Name.Length > 0 ? screen.Name : Tr("내장 화면", "Built-in display");
            return new PcFader(Knob.Of(screen), $"{part.Name} {monitor}", screens.Count > 1 ? monitor : part.Name, part.Glyph, screen.Percent);
        })];
    }
}
