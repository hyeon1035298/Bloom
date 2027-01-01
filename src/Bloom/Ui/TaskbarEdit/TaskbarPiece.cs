using System;
using System.Collections.Generic;
using System.Linq;
using Bloom.Addons;
using Bloom.Search;

namespace Bloom.Ui;

/// Something that can be put on the taskbar or its island and taken off again: the part it is there (TaskbarPart.Id)
/// and the setting behind it. `Off` and `On` are the setting's values without it and with it.
internal sealed record TaskbarPiece(TaskbarView View, string Part, string Key, object Off, object On)
{
    /// In the order the card shows them: what is asked for most first.
    internal static readonly TaskbarPiece[] All =
    [
        new(TaskbarView.Bar, "start", "start.mode", "hidden", "bloom"),
        new(TaskbarView.Bar, "usage", "usage.enabled", false, true),
        new(TaskbarView.Bar, "media", "media.enabled", false, true),
        new(TaskbarView.Bar, "clock", "tray.clock", "hidden", "time"),
        new(TaskbarView.Bar, "tray.volume", "tray.hideVolume", true, false),
        new(TaskbarView.Bar, "tray.network", "tray.hideNetwork", true, false),
        new(TaskbarView.Bar, "tray.bell", "tray.bell", "hidden", "shown"),
        new(TaskbarView.Bar, "tray.battery", "tray.hideBattery", true, false),
        new(TaskbarView.Bar, "tray.microphone", "tray.hideMicrophone", true, false),
        new(TaskbarView.Bar, "tray.copilot", "tray.hideCopilot", true, false),
        new(TaskbarView.Bar, "tray.location", "tray.hideLocation", true, false),
        new(TaskbarView.Bar, "tray.studio", "tray.hideStudioEffects", true, false),
        new(TaskbarView.Bar, "tray.recall", "tray.hideRecall", true, false),
        new(TaskbarView.Bar, "tray.language", "tray.hideLanguageBar", true, false),
        new(TaskbarView.Bar, "tray.languageExtras", "tray.hideLanguageExtras", true, false),
        new(TaskbarView.Island, "clock", "island.showClock", false, true),
        new(TaskbarView.Island, "media", "island.showMedia", false, true),
        new(TaskbarView.Island, "usage", "island.showUsage", false, true),
        new(TaskbarView.Island, "memory", "island.showMemory", false, true),
        new(TaskbarView.Island, "cpu", "island.showCpu", false, true),
    ];

    /// The ones this add-on has.
    public static IEnumerable<TaskbarPiece> Of(TaskbarView view, AddonSchema schema) => All.Where(p => p.View == view && schema[p.Key] is not null);

    public static TaskbarPiece? Of(TaskbarView view, AddonSchema schema, string part) => Of(view, schema).FirstOrDefault(p => p.Part == part);

    /// The ones the card shows: none for an island that is off, no battery on a PC without one.
    public static IEnumerable<TaskbarPiece> Offered(TaskbarView view, AddonSchema schema, AddonValues v, bool battery) =>
        view == TaskbarView.Island && !v.Bool("island.enabled") ? [] : Of(view, schema).Where(p => battery || p.Part != "tray.battery");

    /// One with a picture of its own on the card (TaskbarEditTile); the tray's small icons are chips.
    public bool Tile => !Part.StartsWith("tray.", StringComparison.Ordinal);

    public bool Shown(AddonValues v) => Off is bool off ? v.Bool(Key) != off : v.Text(Key) != (string)Off;

    public void Show(AddonValues v, bool shown)
    {
        object to = shown ? On : Off;
        if (to is bool on) v.Set(Key, on);
        else v.Set(Key, (string)to);
    }

    public string Name(AddonSchema schema) => Key switch
    {
        "media.enabled" or "island.showMedia" => Tr("재생 중인 곡", "Now playing"),
        "usage.enabled" or "island.showUsage" => Tr("AI 사용량", "AI Usage"),
        "start.mode" => Tr("시작 버튼", "Start button"),
        "tray.clock" => Tr("시계", "Clock"),
        _ => SettingsView.ChipName(schema[Key]!),
    };

    public char Glyph => Key switch
    {
        "media.enabled" => AddonPreviews.ChipGlyph("island.showMedia"),
        "usage.enabled" => AddonPreviews.ChipGlyph("island.showUsage"),
        "tray.clock" => AddonPreviews.ChipGlyph("island.showClock"),
        "start.mode" => StartGlyph,
        _ => AddonPreviews.ChipGlyph(Key) is var glyph and not '\0' ? glyph : G.App,
    };

    /// Four squares, as Windows' own start button.
    private const char StartGlyph = '\uF0E2';
}
