using System;
using System.IO;
using System.Linq;
using Bloom.Addons;
using Bloom.Search;

namespace Bloom.Ui;

/// A folder, the running folder, a folder being made, and an app that is in none.
internal sealed partial class TaskbarEditSheet
{
    private void Folders(TaskbarEditRows rows, string id)
    {
        var status = edit.Addon.Status();
        var state = edit.Addon.State(status);
        if (id == TaskbarEdit.NewFolder) Head(rows, G.Folder, Tr("새 폴더", "New folder"));
        var editor = new TaskbarEditor(edit.Host, edit.Addon, Values, state, edit.Folder, status, edit.Again, alone: true) { Changed = edit.Changed, Changes = (key, change) => edit.Change(key, change, again: true) };
        rows.Block(editor, 0, 4);
        if (id == TaskbarEdit.NewFolder || editor.SettingsLocked) return;
        rows.Heading(Tr("모든 폴더", "All folders"));
        Level(rows, Tr("폴더 창 크기", "Folder window size"), "folders.popupScale");
        Toggle(rows, Tr("앱 이름 보이기", "Show app names"), null, "folders.showLabels");
        if (id != "running") Toggle(rows, Tr("실행 중 폴더", "Running apps folder"), Tr("고정하지 않은 앱을 모읍니다", "Gathers apps that aren't pinned"), "folders.autoRunning");
        Fine(rows);
    }

    /// An app pinned or running outside any folder: a folder is what can be made of it here.
    private void LooseApp(TaskbarEditRows rows, string appId)
    {
        var status = edit.Addon.Status();
        var state = edit.Addon.State(status);
        var part = edit.Layout?.App(appId);
        AppEntry? shortcut = null;
        var (name, file) = Loose(appId, state);
        if (state?.Source is not null && part is { Arrival: not 0 } cell)
        {
            shortcut = TaskbarShortcut.Find(cell, state, edit.Host.Apps.Apps);
            file = shortcut?.Path;
            name = shortcut?.Name ?? Tr("앱", "App");
        }
        Head(rows, G.App, name);
        if (Schema["folders.enabled"] is null) return;
        if (!Values.Bool("folders.enabled"))
        {
            Toggle(rows, Tr("작업표시줄 폴더", "Taskbar Folders"), Tr("고정한 앱을 폴더로 묶습니다", "Group pinned apps into folders"), "folders.enabled", again: true);
            Fine(rows);
            return;
        }
        if ((Values.TaskbarRoute == TaskbarMode.Route.Own || status.Note == RunningNote.Own) &&
            TaskbarEditor.ReadOnlyWhy(edit.Addon, state, status) is { } why)
        {
            rows.Note(why);
            Fine(rows);
            return;
        }
        if (string.IsNullOrWhiteSpace(file) || state?.Source is not null && part is null)
        {
            rows.Note(Tr("바로 가기 없음", "No shortcut"));
            Fine(rows);
            return;
        }
        bool Current()
        {
            var statusNow = edit.Addon.Status();
            if (part is not { } selected || state?.Source is not { } source ||
                edit.Addon.State(statusNow) is not { } now || now.Source != source ||
                TaskbarEditor.ReadOnlyWhy(edit.Addon, now, statusNow) is not null) return false;
            if (shortcut is null) return Loose(appId, now).file == file && edit.CurrentApp(selected, source.Pid);
            var current = TaskbarShortcut.Find(selected, now, edit.Host.Apps.Apps);
            return current?.Path == file && current.Target == shortcut.Target && current.AppId == shortcut.AppId &&
                current.Arguments == shortcut.Arguments && edit.CurrentApp(selected, source.Pid);
        }
        rows.Button(Tr("이 앱으로 폴더를 만들 수 있습니다", "You can make a folder with this app"), null, Tr("새 폴더", "New folder"), () =>
        {
            if (edit.Part != "app" || edit.PartName != appId || edit.Folder.Busy) return;
            if (edit.Folder.StartWith(file, name, state?.Source is null ? null : Current)) edit.Pick(TaskbarEdit.NewFolder);
            else edit.Again();
        });
        rows.Note(Tr("작업표시줄에서 앱을 다른 앱 위로 끌어다 놓아도 폴더가 됩니다.", "Dragging an app onto another on the taskbar makes a folder too."));
        Fine(rows);
    }

    /// The name and the file of an app that is in no folder; no file when the add-on tells none.
    private (string name, string? file) Loose(string appId) => Loose(appId, edit.Addon.State());

    private static (string name, string? file) Loose(string appId, TaskbarState? state)
    {
        var pin = state?.Pinned.FirstOrDefault(p => p.Kind == "app" && p.AppId == appId);
        string? file = pin?.Path is { Length: > 0 } path ? path : null;
        if (state?.Source is not null && file is not null && state.Pinned.Count(p =>
            p.Kind == "app" && string.Equals(p.Path, file, StringComparison.OrdinalIgnoreCase)) != 1) file = null;
        return (pin?.Name ?? (file is null ? Tr("앱", "App") : Path.GetFileNameWithoutExtension(file)), file);
    }
}
