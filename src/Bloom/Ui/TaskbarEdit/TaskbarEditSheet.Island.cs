using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media;
using Bloom.Native;
using Bloom.Search;

namespace Bloom.Ui;

/// The hidden island and its items.
internal sealed partial class TaskbarEditSheet
{
    private static readonly string[] Along = ["left", "center", "right"];

    /// The setting with an item's place on the island; null for the island itself.
    private static string? Slot(string part) => part is "clock" or "media" or "usage" or "memory" or "cpu" ? $"island.{part}At" : null;

    private void Island(TaskbarEditRows rows)
    {
        string title = NameOf("island", "");
        if (!Values.Bool("island.enabled"))
        {
            Head(rows, G.Screen, title);
            rows.Button(Tr("작업표시줄이 숨고 화면 가장자리에 작은 섬이 남습니다", "Hides the taskbar and leaves a compact island at the screen edge"), null, Tr("켜기", "Turn On"), () => Use(true));
            Fine(rows);
            return;
        }
        Head(rows, G.Screen, title, TaskbarEditHead.Button(G.Hide, Tr("끄기", "Turn off"), () => Use(false)));
        Drawn(rows, Tr("작업표시줄 부르기", "Show taskbar on"), "island.reveal");
        if (Schema["island.color"] is { } color)
            rows.Dots(Tr("색", "Color"), color.Options.Select(o => (o.Value, o.Name.Shown, o.Value == "white" ? Color.FromRgb(0xFA, 0xFA, 0xFA) : Color.FromRgb(0x11, 0x11, 0x11))), Values.Text("island.color"), v => edit.Change("island.color", () => Values.Set("island.color", v)));
        Level(rows, Tr("크기", "Size"), "island.height");
        Level(rows, Tr("비침", "Transparency"), "island.transparency");
        Level(rows, Tr("포인터를 올리면 비침", "Opacity on hover"), "island.hoverTransparency");
        Font(rows);
        Fine(rows);
    }

    /// The island lives in the add-on's auto-hide and needs Windows' own: all three go on and off together.
    private void Use(bool on)
    {
        edit.Change("island.enabled", () =>
        {
            Values.Set("island.enabled", on);
            Values.Set("autohide.enabled", on);
            SystemControl.SetTaskbarAutoHide(on);
        }, again: true);
    }

    private void Font(TaskbarEditRows rows)
    {
        if (Schema["island.font"] is null) return;
        string now = Values.Text("island.font");
        var options = new List<(string, string)> { ("", Tr("기본", "Default")) };
        options.AddRange(InstalledFonts.All);
        string value = options.Find(o => string.Equals(o.Item1, now, StringComparison.OrdinalIgnoreCase)).Item1 ?? now;
        if (!options.Exists(o => o.Item1 == value)) options.Insert(1, (now, now)); // one that is no longer installed
        rows.Menu(Tr("글꼴", "Font"), options.ToArray(), value, v => edit.Change("island.font", () => Values.Set("island.font", v)));
    }

    private void IslandItem(TaskbarEditRows rows, string part)
    {
        PieceHead(rows, part);
        if (part == "usage") UsageLook(rows);
        if (part == "clock") Choice(rows, Tr("시간 표시", "Time format"), "tray.clockFormat");
        // in the order they lie along the edge
        string key = Slot(part)!;
        if (Schema[key] is { } item)
            rows.Choice(Tr("자리", "Position"), item.Options.OrderBy(o => Array.IndexOf(Along, o.Value)).Select(o => (o.Value, OptionName(key, o))).ToArray(), Values.Text(key), v => edit.Change(key, () => Values.Set(key, v)));
        rows.Note(Tr("아일랜드에서 끌어서 옮길 수도 있습니다.", "You can also drag it along the island."));
        Fine(rows);
    }

    /// An item was dragged to another end of the edge.
    public void MoveTo(string part, IslandPlace place)
    {
        if (Slot(part) is not { } key || Schema[key] is null) return;
        string to = place switch { IslandPlace.Start => "left", IslandPlace.End => "right", _ => "center" };
        if (Values.Text(key) == to) return;
        edit.Change(key, () => Values.Set(key, to));
        edit.Pick(part);
    }
}
