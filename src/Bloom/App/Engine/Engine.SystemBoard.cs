using System;
using System.Collections.Generic;
using System.Linq;
using Bloom.Native;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.App;

/// The mixer and switches beside the output devices and actions. Their order here is also the keyboard's.
internal sealed partial class Engine
{
    /// The left column's part of the width and the right one's.
    private const double SystemLeft = 776, SystemRight = 392;

    /// The room over the second header of a column, past its own.
    private const double SystemGap = 12;

    private static readonly string[] SwitchIds = ["sys:mic", "sys:dark", "sys:bluetooth", "sys:hidden", "sys:ext", "sys:wifi"];

    private static readonly (string id, char glyph)[] OneShots = [("sys:sleep", G.Power), ("sys:display", G.Screen), ("sys:recycle", G.Delete)];

    private List<Section> SystemBoard()
    {
        var board = new ViewBoard();
        var pc = PcFor([PcPart.Mixer]);
        var outs = pc.Outputs;
        string devices = Tr("소리 출력 장치", "Audio Output Device"), switches = Tr("켜고 끄기", "Switches"), once = Tr("바로 실행", "Actions");

        var cards = new Section(switches) { Place = board.In(0, switches, share: SystemLeft, gap: SystemGap, into: SwitchCard.List) };
        foreach (string id in SwitchIds)
            if (SwitchItem(id) is { } item) cards.Items.Add(item);

        string? count = outs is null ? null : Tr($"{outs.Count}개", $"{outs.Count}");
        var outputs = new Section(devices) { Place = board.In(1, devices, count, SystemRight, into: DeviceRow.List) };
        if (outs is { Count: > 0 })
            foreach (var device in outs) outputs.Items.Add(OutputItem(pc, device));
        else outputs.Items.Add(new ResultItem
        {
            Id = "sys:output:none",
            Kind = ItemKind.Info,
            Title = outs is null ? PcWords.Checking : PcWords.NoOutput,
            PrimaryLabel = "",
            Data = (Func<ResultItem, Row>)(x => DeviceRow.Make(x, G.Volume, false)),
        });

        var doing = new Section(once) { Place = board.In(1, once, share: SystemRight, gap: SystemGap, into: DeviceRow.List) };
        foreach (var (id, glyph) in OneShots)
        {
            if (SysItem(id) is not { } item) continue;
            item.Data = (Func<ResultItem, Row>)(x => CommandCard.Make(x, glyph, id == "sys:recycle" ? Pc.BinSize : null));
            doing.Items.Add(item);
        }
        return [SoundSection(pc, board), cards, outputs, doing];
    }

    /// The same mixer while a volume is being typed. Enter and the arrows act on the master, never on all the apps.
    private Section SoundSection(PcState pc, ViewBoard? board = null)
    {
        string sound = Tr("소리", "Sound");
        var stage = new Section(sound);
        if (board is not null) stage.Place = board.In(0, sound, share: SystemLeft);
        var outputs = pc.Outputs;
        var item = ToggleItem(Array.Find(Toggles, t => t.Id == "sys:mute")!);
        string Label() => pc.Output.Value is null ? "" : PartLabel(PcPart.Volume, pc, false);
        item.PrimaryLabel = Label();
        item.Run = () => Hush(pc, Knob.Output, pc.Output);
        item.MoreActions = () => PartActions(PcPart.Volume, pc);
        item.Data = (Func<ResultItem, Row>)(x =>
        {
            var view = new PcMixerView(pc);
            bool refreshing = false;
            view.Updated += () =>
            {
                string next = Label();
                if (x.PrimaryLabel != next)
                {
                    x.PrimaryLabel = next;
                    host.Window.ItemChanged(x);
                }
                // Keep a drag in place. Only the list beside the mixer needs new rows, and only for a device change.
                if (board is null || refreshing || pc.Outputs is not { } now || ReferenceEquals(outputs, now) || outputs is not null && outputs.SequenceEqual(now)) return;
                refreshing = true;
                _ = view.Dispatcher.BeginInvoke(() =>
                {
                    if (view.IsVisible) host.Window.DataChanged();
                });
            };
            return SoundRow.Make(x, view, pc, host.Window.SelectRow);
        });
        stage.Items.Add(item);
        return stage;
    }

    /// Null: not known yet, or not on this PC.
    private ResultItem? SwitchItem(string id)
    {
        if (SysItem(id) is not { } item) return null;
        bool radio = id is "sys:bluetooth" or "sys:wifi";
        bool? on = id switch
        {
            "sys:mic" => SysRead(id, () => Pc.Muted(true)) is { } muted ? !muted : null, // the card is the microphone, not its muting
            "sys:dark" => IsDark,
            "sys:bluetooth" or "sys:wifi" => RadioOn(id),
            "sys:hidden" => ShowsHiddenFiles,
            _ => ShowsExtensions,
        };
        string state = on is { } value ? value ? Tr("켜짐", "On") : Tr("꺼짐", "Off") : radio && radiosAt == 0 ? Tr("확인하는 중…", "Checking…") : Tr("이 PC에서 사용 불가", "Not available on this PC");
        item.Title = id switch
        {
            "sys:mic" => Tr("마이크", "Microphone"),
            "sys:hidden" => Tr("숨김 파일", "Hidden Files"),
            "sys:ext" => Tr("확장자", "Extensions"),
            _ => item.Title,
        };
        char glyph = id switch
        {
            "sys:dark" => '\uE708',
            "sys:hidden" when on != true => G.Hide,
            _ => item.Icon.Glyph,
        };
        item.Data = (Func<ResultItem, Row>)(x => SwitchCard.Make(x, glyph, on, state));
        return item;
    }

    private static ResultItem OutputItem(PcState pc, SystemControl.AudioDevice device) => new()
    {
        Id = "sys:output:" + device.Id,
        Kind = ItemKind.Toggle,
        Title = device.Name,
        PrimaryLabel = device.Default ? "" : Tr("이 장치로 듣기", "Use this device"),
        Run = device.Default ? null : () => pc.ChooseDevice(device),
        StayOpen = true,
        Data = (Func<ResultItem, Row>)(x => DeviceRow.Make(x, PcGlyphs.Of(device), device.Default)),
    };

    /// QA: what was read of the PC is forgotten, for another one put in its place (PcSwitches.Now).
    internal static void ForgetPcForQa()
    {
        ForgetReads();
        radiosAt = 0;
    }
}
