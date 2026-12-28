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
        var state = edit.Addon.State();
        if (id == TaskbarEdit.NewFolder) Head(rows, G.Folder, Tr("새 폴더", "New folder"));
        var editor = new TaskbarEditor(edit.Host, edit.Addon, Values, state, edit.Folder, TaskbarEditor.ReadOnlyWhy(edit.Addon, state, running: true), edit.Again, alone: true) { Changed = edit.Changed, Changes = (key, change) => edit.Change(key, change, again: true) };
        rows.Block(editor, 0, 4);
        if (id == TaskbarEdit.NewFolder) return;
        rows.Heading(Tr("모든 폴더", "All folders"));
        Level(rows, Tr("폴더 창 크기", "Folder window size"), "folders.popupScale");
        Toggle(rows, Tr("앱 이름 보이기", "Show app names"), null, "folders.showLabels");
        if (id != "running") Toggle(rows, Tr("실행 중 폴더", "Running apps folder"), Tr("고정하지 않은 앱을 모읍니다", "Gathers apps that aren't pinned"), "folders.autoRunning");
        Fine(rows);
    }

    /// An app pinned or running outside any folder: a folder is what can be made of it here.
    private void LooseApp(TaskbarEditRows rows, string appId)
    {
        var (name, file) = Loose(appId);
        Head(rows, G.App, name);
        if (Schema["folders.enabled"] is null) return;
        if (!Values.Bool("folders.enabled"))
        {
            Toggle(rows, Tr("작업표시줄 폴더", "Taskbar Folders"), Tr("고정한 앱을 폴더로 묶습니다", "Group pinned apps into folders"), "folders.enabled", again: true);
            Fine(rows);
            return;
        }
        rows.Button(Tr("이 앱으로 폴더를 만들 수 있습니다", "You can make a folder with this app"), null, Tr("새 폴더", "New folder"), () =>
        {
            edit.Folder.StartWith(file, name);
            edit.Pick(TaskbarEdit.NewFolder);
        });
        rows.Note(Tr("작업표시줄에서 앱을 다른 앱 위로 끌어다 놓아도 폴더가 됩니다.", "Dragging an app onto another on the taskbar makes a folder too."));
        Fine(rows);
    }

    /// The name and the file of an app that is in no folder; no file when the add-on tells none.
    private (string name, string? file) Loose(string appId)
    {
        var pin = edit.Addon.State()?.Pinned.FirstOrDefault(p => p.Kind == "app" && p.AppId == appId);
        string? file = pin?.Path is { Length: > 0 } path ? path : null;
        return (pin?.Name ?? (file is null ? Tr("앱", "App") : Path.GetFileNameWithoutExtension(file)), file);
    }
}
