using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Bloom.Core;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.App;

/// The parts of the PC on the home (`system.` keys, PcPart), each a block of its own (Ui\Home\Parts\PartViews.cs). What a
/// part shows follows the PC by itself while it is on screen (PcView), so the block is not drawn anew for it. In a picture
/// it shows a PC that is made up.
internal sealed partial class Engine
{
    private bool hearsPc;

    /// The PC for a block of `parts`.
    private PcState PcFor(IReadOnlyList<PcPart> parts)
    {
        if (sampling)
        {
            sampled = true;
            return HomeSamples.Pc(parts);
        }
        if (!hearsPc)
        {
            hearsPc = true;
            PcState.Now.Said += HearPc;
            PcState.Now.Changed += () =>
            {
                lock (sysReads) sysReads.Clear(); // a search that follows reads anew what was changed here
            };
        }
        return PcState.Now;
    }

    private Section PartsBlock(List<HomeWidget> widgets)
    {
        var part = PcPart.OnHome(widgets[0].Key)!;
        if (widgets[0].Collapsed) return new Section(part.Name); // its header asks the PC nothing
        var pc = PcFor([part]);
        int count = PartViews.Count(part, pc);
        T Counted<T>(T view) where T : PcView
        {
            view.Updated += () =>
            {
                if (PartViews.Count(part, pc) != count) host.Window.DataChanged(); // a monitor or a drive came: another size
            };
            return view;
        }

        bool mixes = part == PcPart.Mixer, tells = PcGauge.Tells(part);
        var block = new Section(mixes || tells ? part.Name : null) { ChoiceKey = $"{count}", Size = wide => PartViews.Size(part, wide, count) };
        if (tells)
        {
            block.Lay = spot =>
            {
                var body = PcGaugesView.In(spot, part, pc);
                Counted((PcView)body.Card!);
                return body;
            };
            return block;
        }

        TextBlock? sounds = null; // at the end of the mixer's header, the device that sounds
        string Sounding() => pc.DefaultOutput?.Name ?? "";
        var plate = new Size(HomeColumns.ColumnMin, HomeGrid.High(block.Size(HomeSpot.Words(HomeColumns.ColumnMin)).Usual + 1));
        block.Lay = spot =>
        {
            plate = new Size(spot.Wide, HomeGrid.High(spot.Modules));
            return mixes ? HomeBody.Of(1, new Grid { Margin = new Thickness(0, -PcMixView.Past.Top, 0, -PcMixView.Past.Bottom) }) : HomeBody.Filling(1, new Grid());
        };
        block.Items.Add(PartItem(part, pc, part.HomeKey, () => mixes ? PartGround.Line : PartGround.Plate, () =>
        {
            var view = Counted(PartViews.Of(part, pc, plate));
            if (view is PcLeaveView leave) leave.Leaves += Leave;
            if (mixes) view.Updated += () => sounds?.Text = Sounding();
            return view;
        }));
        if (!mixes) return block;
        block.Open = () => OpenPage(SystemPage.Sound);
        block.Choice = () =>
        {
            sounds = Theme.T(Sounding(), 12, Theme.P.TextFaint);
            HeadEnd.SetGives(sounds, 1);
            return sounds;
        };
        return block;
    }

    /// A part as an item of a block: `make` draws it for the place it has there, and `ground` is what it lies on then.
    private ResultItem PartItem(PcPart part, PcState pc, string id, Func<PartGround> ground, Func<PcView> make)
    {
        PcView? view = null;
        bool Turns() => view is PcTileView { Turns: true };
        return new ResultItem
        {
            Id = id,
            Kind = ItemKind.Info,
            Title = part.Name,
            Icon = IconSpec.Of(part.Glyph),
            StayOpen = true, // what opens something else hides the launcher itself
            Run = () => RunPart(part, pc, Turns()),
            MoreActions = () => PartActions(part, pc),
            Data = (Func<ResultItem, Row>)(item => PartRow.Make(item, view = make(), ground(), () => PartLabel(part, pc, Turns()), host.Window.ItemChanged, host.Window.SelectRow)),
        };
    }

    /// What Windows did not do is said where it was asked for.
    private void HearPc(PcMessage message)
    {
        if (message.Kind == PcMessageKind.NotChanged && PcView.AnyIn(host.Window)) host.Window.ShowToast(message.Words);
    }

    private void OpenPage(SystemPage page)
    {
        host.Window.Dismiss();
        host.OpenSystem(page);
    }

    /// How the switch of a part stands; null: it has none that does something.
    private static bool? SwitchOf(PcPart part, PcState pc) => PcRow.Of(part, pc, home: true)?.Switch;

    /// What Enter does on a part, in a word. `turns`: it turns the part's switch, which there is no other way to on it.
    private static string PartLabel(PcPart part, PcState pc, bool turns)
    {
        if (part == PcPart.Output) return pc.Outputs is { Count: > 1 } ? Tr("바꾸기", "Change") : Tr("열기", "Open");
        if (part == PcPart.Volume) return pc.Output.Value is { Muted: true } ? Tr("소리 켜기", "Unmute") : Tr("소리 끄기", "Mute");
        if (part == PcPart.Microphone || part == PcPart.MicrophoneVolume) return pc.Microphone.Value is { Muted: true } ? Tr("마이크 켜기", "Unmute mic") : Tr("마이크 끄기", "Mute mic");
        if ((turns || part == PcPart.DarkMode) && SwitchOf(part, pc) is { } on) return on ? Tr("끄기", "Turn off") : Tr("켜기", "Turn On");
        if (part == PcPart.ScreenOff) return Tr("끄기", "Turn off");
        return part == PcPart.Capture ? Tr("실행", "Run") : part == PcPart.Power ? Tr("고르기", "Choose") : Tr("열기", "Open");
    }

    private void RunPart(PcPart part, PcState pc, bool turns)
    {
        if (part == PcPart.Volume) Hush(pc, Knob.Output, pc.Output);
        else if (part == PcPart.Microphone || part == PcPart.MicrophoneVolume) Hush(pc, Knob.Microphone, pc.Microphone);
        else if (turns && SwitchOf(part, pc) is { } on) PcRow.Turn(part, pc, !on);
        else if (part == PcPart.Wifi) OpenPage(SystemPage.Wifi);
        else if (part == PcPart.Bluetooth) OpenPage(SystemPage.Bluetooth);
        else if (part == PcPart.Mixer) OpenPage(SystemPage.Sound);
        else if (part == PcPart.Output)
        {
            if (pc.Outputs is { Count: > 1 } devices) host.Window.Choose(part.Name, OutputActions(pc), select: Math.Max(0, devices.ToList().FindIndex(device => device.Default)));
            else OpenPage(SystemPage.Sound);
        }
        else if (part == PcPart.Power) host.Window.Choose(part.Name, EndingActions(pc));
        else
        {
            if (part != PcPart.DarkMode && part != PcPart.Capture) host.Window.Dismiss(); // Windows' settings, or the screen goes off
            if (part == PcPart.Brightness) pc.OpenSettings(WindowsPage.Display);
            else PcKey.Press(part, pc, host.RunCommand);
        }
    }

    private static void Hush(PcState pc, Knob knob, PcValue<Native.SoundVolume> now)
    {
        if (now.Value is { } volume) pc.Mute(knob, !volume.Muted);
    }

    /// Ctrl+K on a part: what its switch, its line, its list or its keys do.
    private List<ActionItem> PartActions(PcPart part, PcState pc)
    {
        if (part == PcPart.Output) return OutputActions(pc);
        if (part == PcPart.Power) return EndingActions(pc);
        if (part.Shape == PcPartShape.Row && part != PcPart.Microphone)
        {
            if (SwitchOf(part, pc) is not { } on) return [];
            return [new() { Title = on ? Tr("끄기", "Turn off") : Tr("켜기", "Turn On"), Glyph = part.Glyph, StayOpen = true, Run = () => PcRow.Turn(part, pc, !on) }];
        }
        const double half = 50;
        var slid = part == PcPart.Mixer ? PcPart.Volume : part;
        if (!PcFader.Of(slid, pc).Exists(fader => fader.Percent is not null)) return [];
        ActionItem Step(string title, string keys, int steps) => new() { Title = title, Keys = keys, Glyph = slid.Glyph, StayOpen = true, Run = () => PcFader.Step(PcFader.Of(slid, pc), pc, steps) };
        List<ActionItem> steps = [Step(Tr("10% 작게", "10% lower"), "←", -1), Step(Tr("10% 크게", "10% higher"), "→", 1)];
        if (slid == PcPart.Volume) steps.Add(new() { Title = Tr("50%로", "Set to 50%"), Glyph = slid.Glyph, StayOpen = true, Run = () => pc.Set(Knob.Output, half) });
        return steps;
    }

    /// What the sound can come out of, each of which makes it the one.
    internal static List<ActionItem> OutputActions(PcState pc) =>
        [.. (pc.Outputs ?? []).Select(device => new ActionItem { Title = device.Name, Glyph = PcGlyphs.Of(device), On = device.Default, StayOpen = true, Run = () => pc.ChooseDevice(device) })];

    private List<ActionItem> EndingActions(PcState pc) =>
        [.. PcEnding.All(pc).Where(ending => ending.Can).Select(ending => new ActionItem { Title = ending.Name, Glyph = ending.Glyph, StayOpen = true, Run = () => Leave(ending) })];

    /// By the launcher's own entries: they ask where something may be lost, save, and say so where Windows refused.
    private void Leave(PcEnding ending)
    {
        if (ending.Kind == PcEndingKind.Sleep)
        {
            host.Window.Dismiss();
            SysItem("sys:sleep")?.Run?.Invoke();
        }
        else host.RunCommand(ending.Kind switch { PcEndingKind.Lock => "cmd:lock", PcEndingKind.Restart => "cmd:restart", _ => "cmd:shutdown" });
    }
}
