using System;
using System.Collections.Generic;
using System.Linq;
using Bloom.Native;
using static Bloom.Native.SystemControl;

namespace Bloom.App;

/// The volumes, the devices, the mixer, and the sliders of all of them and of the monitors.
internal sealed partial class PcState
{
    /// Windows announces the microphone's level nowhere.
    private const int LevelMs = 60;

    private PcValue<SoundVolume> output, microphone;
    private IReadOnlyList<AudioDevice>? outputs, microphones;
    private IReadOnlyList<MixerApp>? mixer;
    private bool canChooseDevice;

    private readonly Slides slides = new();

    private IDisposable? watch; // the worker's, as the meter
    private SoundMeter? meter;

    /// The default devices' volume; missing: the PC has no such device.
    public PcValue<SoundVolume> Output => output;
    public PcValue<SoundVolume> Microphone => microphone;

    public IReadOnlyList<AudioDevice>? Outputs => outputs;
    public IReadOnlyList<AudioDevice>? Microphones => microphones;
    public AudioDevice? DefaultOutput => outputs?.FirstOrDefault(d => d.Default);
    public AudioDevice? DefaultMicrophone => microphones?.FirstOrDefault(d => d.Default);

    /// Where false, ChooseDevice opens Windows' sound settings.
    public bool CanChooseDevice => canChooseDevice;

    public IReadOnlyList<MixerApp>? Mixer => mixer;

    /// How loud the microphone is, 0 to 1, as it is to be drawn.
    public double Level { get; private set; }

    /// A slider went to `percent`, 0 to 100, as often as it moves: it shows there at once, and the PC gets what it can take
    /// of it and the last value always. Sound above nothing turns a muted output or program on again.
    public void Set(Knob knob, double percent)
    {
        percent = Math.Clamp(percent, 0, 100);
        if (Shown(knob) is { } volume) Show(knob, new SoundVolume(percent, volume.Muted && !knob.Unmutes(percent)));
        if (slides.Put(knob, percent)) Write(knob, percent);
    }

    /// Of Output, Microphone or a program.
    public void Mute(Knob knob, bool muted)
    {
        if (Shown(knob) is { } volume) Show(knob, volume with { Muted = muted });
        if (slides.Mute(knob, muted)) MuteNow(knob, muted);
    }

    /// Makes an output or a microphone the default one.
    public void ChooseDevice(AudioDevice device)
    {
        if (!canChooseDevice)
        {
            OpenSettings(WindowsPage.Sound);
            return;
        }
        // what a slider still has to give is for the device that was the default until now
        foreach (var (knob, left) in slides.Flush(k => k.Kind is KnobKind.Output or KnobKind.Microphone))
        {
            if (left.Percent is { } percent) Write(knob, percent);
            if (left.Muted is { } muted) MuteNow(knob, muted);
        }
        bool mic = microphones?.Any(d => d.Id == device.Id) == true;
        ref var list = ref mic ? ref microphones : ref outputs;
        Put(ref list, list?.Select(d => d with { Default = d.Id == device.Id }).ToList());
        Ask(sound, () => Unless(mic ? pc.SetDefaultInput(device.Id) : pc.SetDefaultOutput(device.Id)), () =>
        {
            Again(PcWant.Sound, ReadDevices);
            Again(PcWant.Sound, ReadVolumes);
        });
    }

    // ── sliders ─────────────────────────────────────────────────────────────────────────────────
    /// What a knob shows now; a monitor is never muted. Null: it is not there, or not read yet.
    private SoundVolume? Shown(Knob knob) => knob.Kind switch
    {
        KnobKind.Output => output.Value,
        KnobKind.Microphone => microphone.Value,
        KnobKind.App => mixer?.FirstOrDefault(a => a.Key == knob.Id) is { } app ? new SoundVolume(app.Percent, app.Muted) : null,
        _ => screenList?.FirstOrDefault(s => s.Id == knob.Id) is { } screen ? new SoundVolume(screen.Percent, false) : null,
    };

    private void Show(Knob knob, SoundVolume volume)
    {
        switch (knob.Kind)
        {
            case KnobKind.Output: Put(ref output, new(volume)); break;
            case KnobKind.Microphone: Put(ref microphone, new(volume)); break;
            case KnobKind.App: Put(ref mixer, mixer?.Select(a => a.Key == knob.Id ? a with { Percent = volume.Percent, Muted = volume.Muted } : a).ToList()); break;
            default: Put(ref screenList, screenList?.Select(s => s.Id == knob.Id ? s with { Percent = volume.Percent } : s).ToList()); break;
        }
    }

    private PcWorker WorkerOf(Knob knob) => knob.Kind == KnobKind.Screen ? screens : sound;

    private IReadOnlyList<string> SessionsOf(Knob knob) => knob.Kind == KnobKind.App ? mixer?.FirstOrDefault(a => a.Key == knob.Id)?.Ids ?? [] : [];

    private void Write(Knob knob, double percent)
    {
        long? slide = slides.IdOf(knob);
        var sessions = SessionsOf(knob);
        WorkerOf(knob).Do(() =>
        {
            bool done = Try(() => SetNow(knob, sessions, percent), false);
            Tell(null, () => Written(knob, slide, done));
        });
    }

    private bool SetNow(Knob knob, IReadOnlyList<string> sessions, double percent)
    {
        bool unmutes = knob.Unmutes(percent);
        return knob.Kind switch
        {
            KnobKind.Output => pc.SetVolumeOf(false, percent) && (!unmutes || pc.Muted(false) != true || pc.SetMuted(false, false)),
            KnobKind.Microphone => pc.SetVolumeOf(true, percent),
            KnobKind.App => OnEach(sessions, id => pc.SetSessionVolume(id, percent) && (!unmutes || pc.SetSessionMuted(id, false))),
            _ => SetScreen(knob.Id, (int)Math.Round(percent)),
        };
    }

    /// Some of a program's processes can be gone since they were read: false when none is left that took it.
    private static bool OnEach(IReadOnlyList<string> sessions, Func<string, bool> set)
    {
        bool any = false;
        foreach (string id in sessions) any |= set(id);
        return any;
    }

    /// A slider's value is with the PC, or was refused: the next one goes, or what the PC has now is read.
    private void Written(Knob knob, long? slide, bool done)
    {
        // the slider was let go of, and may move for another device already
        bool isOver = slides.IdOf(knob) != slide;
        var next = isOver ? default : slides.Written(knob);
        if (!done && next.Percent is null) Say(PcMessageKind.NotChanged, NotChanged);
        if (isOver) return;
        if (next.Percent is { } percent) Write(knob, percent);
        else if (next.Muted is { } muted) MuteNow(knob, muted);
        else if (knob.Kind != KnobKind.Screen) ReadAgain(knob);
        else if (!done) Again(PcWant.Screens, ReadScreens); // asking a monitor takes as long as setting it, and one that took the value has nothing new to say
    }

    private void MuteNow(Knob knob, bool muted)
    {
        var sessions = SessionsOf(knob);
        Ask(sound, () => Unless(knob.Kind == KnobKind.App ? OnEach(sessions, id => pc.SetSessionMuted(id, muted)) : pc.SetMuted(knob.Kind == KnobKind.Microphone, muted)), () => ReadAgain(knob));
    }

    private void ReadAgain(Knob knob)
    {
        if (knob.Kind == KnobKind.App) Again(PcWant.Mixer, ReadMixer);
        else Again(PcWant.Sound, ReadVolumes);
    }

    // ── the worker's ────────────────────────────────────────────────────────────────────────────
    private void BeginSound(PcHold hold)
    {
        WatchSound(hold);
        ReadVolumes(hold);
        ReadDevices(hold);
        bool can = pc.CanSetDefaultDevice;
        Tell(hold, () => Put(ref canChooseDevice, can));
    }

    private void WatchSound(PcHold hold)
    {
        CloseSoundWatch();
        watch = Try(() => pc.WatchSound(news => Again(hold, news switch
        {
            SoundNews.Volume => ReadVolumes,
            SoundNews.Apps => ReadPrograms,
            SoundNews.Sessions => SessionsChanged,
            _ => DevicesChanged,
        })), null);
    }

    private void CloseSoundWatch()
    {
        watch?.Dispose();
        watch = null;
    }

    private void ReadPrograms(PcHold hold)
    {
        if (begun.TryGetValue(PcWant.Mixer, out var programs)) ReadMixer(programs);
    }

    private void SessionsChanged(PcHold hold)
    {
        WatchSound(hold);
        ReadPrograms(hold);
    }

    private void DevicesChanged(PcHold hold)
    {
        WatchSound(hold);
        ReadVolumes(hold);
        ReadDevices(hold);
        ReadPrograms(hold);
        OpenMeter();
    }

    /// Of the devices that are the default ones now: news of the one before can still come.
    private void ReadVolumes(PcHold hold)
    {
        var (speakers, mic) = (pc.VolumeOf(false), pc.VolumeOf(true));
        Tell(hold, () =>
        {
            if (!slides.IsBusy(Knob.Output)) Put(ref output, new(speakers));
            if (!slides.IsBusy(Knob.Microphone)) Put(ref microphone, new(mic));
        });
    }

    private void ReadDevices(PcHold hold)
    {
        var (speakers, mics) = (pc.Outputs(), pc.Inputs());
        Tell(hold, () =>
        {
            Put(ref outputs, speakers);
            Put(ref microphones, mics);
        });
    }

    private void ReadMixer(PcHold hold)
    {
        var programs = MixerApp.Of(pc.Sessions());
        Tell(hold, () => Put(ref mixer, programs.ConvertAll(a => slides.IsBusy(Knob.Of(a)) && Shown(Knob.Of(a)) is { } shown ? a with { Percent = shown.Percent, Muted = shown.Muted } : a)));
    }

    private void BeginLevel(PcHold hold)
    {
        OpenMeter();
        sound.Every(hold, ReadLevel, LevelMs);
    }

    /// The one before is closed first: Windows shows its sign for as long as the microphone is open.
    private void OpenMeter()
    {
        meter?.Dispose();
        meter = null;
        if (!begun.TryGetValue(PcWant.Level, out var hold)) return;
        meter = pc.OpenMeter(listen: begun.ContainsKey(PcWant.Listen));
        ReadLevel(hold);
    }

    private void ReadLevel(PcHold hold)
    {
        // speech stays under a tenth of the loudest there is: drawn as it is, it would hardly move
        double level = Math.Sqrt(pc.Peak(meter));
        Tell(hold, () => PutLevel(level));
    }

    private void PutLevel(double level)
    {
        if (Level == level) return;
        Level = level;
        LevelChanged?.Invoke();
    }
}
