using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Bloom.Addons;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// What 작업표시줄 꾸미기's card holds for each part of the taskbar: the settings most people change, on the same keys as
/// the settings page, and 세부 설정 to the rest of them there. The bar and what is on it are in .Bar.cs, the folders in
/// .Folders.cs, the island in .Island.cs.
internal sealed partial class TaskbarEditSheet(TaskbarEdit edit)
{
    private const double HeadHeight = 32;

    private AddonSchema Schema => edit.Schema;
    private AddonValues Values => edit.Values;

    /// The lines of a part (a TaskbarPart's id and name); null for no part.
    public TaskbarEditRows? For(string id, string name)
    {
        if (id.Length == 0) return null;
        var rows = new TaskbarEditRows();
        if (edit.View == TaskbarView.Island)
        {
            if (Slot(id) is null) Island(rows);
            else IslandItem(rows, id);
            return rows;
        }
        switch (id)
        {
            case "start":
                Start(rows);
                break;
            case "clock":
                Clock(rows);
                break;
            case "media":
                Song(rows);
                break;
            case "usage":
                Usage(rows);
                break;
            case "folder" or "running" or TaskbarEdit.NewFolder:
                Folders(rows, id);
                break;
            case "app":
                LooseApp(rows, name);
                break;
            case "tray.addon":
                OtherAddon(rows, name);
                break;
            case var tray when tray.StartsWith("tray.", StringComparison.Ordinal):
                Tray(rows, tray, name);
                break;
            default:
                Bar(rows);
                break;
        }
        return rows;
    }

    /// What a part is called: the head of its lines, and its outline to a screen reader.
    public string NameOf(string id, string name)
    {
        if (edit.View == TaskbarView.Island && Slot(id) is null) return Tr("숨김 아일랜드 전체", "Whole Hidden Island");
        if (TaskbarPiece.Of(edit.View, Schema, id) is { } piece) return piece.Name(Schema);
        return id switch
        {
            "folder" => name,
            "page.previous" => Tr("이전 쪽", "Previous page"),
            "page.next" => Tr("다음 쪽", "Next page"),
            "running" => Tr("실행 중 폴더", "Running apps folder"),
            TaskbarEdit.NewFolder => Tr("새 폴더", "New folder"),
            "app" => Loose(name).name,
            "tray.addon" => Owner(name)?.Manifest?.Title(Lang.Code) ?? name,
            "tray.more" => Tr("숨은 아이콘 보기", "Show hidden icons"),
            var tray when tray.StartsWith("tray.", StringComparison.Ordinal) => name.Length > 0 ? name.Split('\n')[0] : Tr("작업표시줄 트레이", "Taskbar Tray"),
            _ => Tr("작업표시줄 전체", "Whole taskbar"),
        };
    }

    // ── the pieces ──────────────────────────────────────────────────────────────────────────────
    /// The first line: a glyph, the part's name and, for the island, its button at the end.
    private static void Head(TaskbarEditRows rows, char glyph, string title, FrameworkElement? button = null)
    {
        var line = new DockPanel { Height = HeadHeight };
        var icon = Theme.Glyph(glyph, 16, Theme.P.TextDim);
        icon.Margin = new Thickness(0, 0, 11, 0);
        line.Children.Add(icon);
        if (button is not null)
        {
            DockPanel.SetDock(button, Dock.Right);
            line.Children.Add(button);
        }
        var words = Theme.T(title, TextSize.Row, Theme.P.Text, Theme.Semi);
        AutomationProperties.SetHeadingLevel(words, AutomationHeadingLevel.Level1);
        line.Children.Add(words);
        rows.Block(line, 0, 6);
    }

    /// The head of a piece, which its tile or chip and the − on its outline take off.
    private void PieceHead(TaskbarEditRows rows, string part)
    {
        if (TaskbarPiece.Of(edit.View, Schema, part) is { } piece) Head(rows, piece.Glyph, piece.Name(Schema));
    }

    private void Fine(TaskbarEditRows rows) => rows.More(Tr("설정 화면에서 나머지 설정을 엽니다", "Opens the rest of these settings in Settings"), () => edit.Fine(TaskbarMap.PartOf(KeyOf(edit.View, edit.Part))));

    /// A setting of the part, for the page it belongs to.
    private static string KeyOf(TaskbarView view, string part) => view == TaskbarView.Island ? "island.enabled" : part switch
    {
        "start" => "start.mode",
        "clock" => "tray.clock",
        "media" => "media.enabled",
        "usage" => "usage.enabled",
        "folder" or "running" or "app" or TaskbarEdit.NewFolder => "folders.enabled",
        var tray when tray.StartsWith("tray.", StringComparison.Ordinal) => "tray.hideVolume",
        _ => "pill.edge",
    };

    /// An option as the settings page words it.
    private static string OptionName(string key, AddonOption o) => TaskbarMap.OptionLabel(key, o.Value) ?? o.EasyName?.Shown ?? SettingsView.OptionName(o.Name.Shown).name;

    /// A choice with a picture each, those options that have one and are not in `but`; `how` replaces what a pick does.
    private void Drawn(TaskbarEditRows rows, string title, string key, string? but = null)
    {
        if (Schema[key] is not { } item) return;
        var options = item.Options.Where(o => o.Value != but).Select(o => (o.Value, OptionName(key, o), AddonPictures.Option(Schema, key, o.Value))).Where(o => o.Item3 is not null).ToArray();
        if (options.Length < 2) return;
        rows.Pictures(title, options.Select(o => (o.Value, o.Item2, o.Item3!)).ToArray(), Values.Text(key), v => edit.Change(key, () => Values.Set(key, v)));
    }

    private void Choice(TaskbarEditRows rows, string title, string key, bool again = false)
    {
        if (Schema[key] is not { } item) return;
        rows.Choice(title, item.Options.Select(o => (o.Value, OptionName(key, o))).ToArray(), Values.Text(key), v => edit.Change(key, () => Values.Set(key, v), again));
    }

    /// A number along its own range.
    private void Level(TaskbarEditRows rows, string title, string key)
    {
        if (Schema[key] is not { Min: { } min, Max: { } max } item) return;
        string unit = item.Split().unit;
        rows.Level(title, Values.Int(key), min, max, 1, n => Say(key, n, unit), n => edit.Change(key, () => Values.Set(key, n)));
    }

    private static string Say(string key, int n, string unit) => TaskbarMap.Special(key, n) ?? (unit is "" or "%" ? $"{n}{unit}" : $"{n} {unit}");

    private void Toggle(TaskbarEditRows rows, string title, string? about, string key, bool again = false)
    {
        if (Schema[key] is null) return;
        rows.Toggle(title, about, Values.Bool(key), on => edit.Change(key, () => Values.Set(key, on), again));
    }
}
