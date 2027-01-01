using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Bloom.Core;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.App;

/// The preview of an app a search found: when it was last opened, its open windows, the files last opened in it, its own
/// name and where it is on the disk, and what else to do with it.
internal sealed partial class Engine
{
    /// Under its windows, and where none is open.
    private const int AppFilesUnder = 3, AppFilesAlone = 6;

    private void AppPreview(ResultPreview p, AppEntry app, ResultItem item)
    {
        p.LargeIcon = true;
        p.About = LastUsed(app.Id) ?? app.Folder ?? (app.Source == "url" ? Tr("바로 가기", "Shortcut") : Tr("앱", "App"));
        p.Windows.AddRange((item.Windows ?? []).Take(WindowTile.Most).Select(w => AppWindow(w, item)));
        p.FactsLast = true;
        // the chosen row has its other way to open beside it: under the windows the room is for them and the files
        p.Steps = item.Steps?.Invoke().Where(a => a.Keys is not null && (p.Windows.Count == 0 || a != item.Side)).ToList() ?? [];
        if (app.Source != "url")
        {
            int shown = p.Windows.Count > 0 ? AppFilesUnder : AppFilesAlone;
            if (AppRecents.Known(app) is not { } files)
                p.Coming = async () => AppFiles(app, await AppRecents.Of(app, AppWindows.IdOf(app, Apps.Apps), item.Windows?.Find(w => w.AppId is not null)?.AppId), shown);
            else if (AppFiles(app, files, shown) is { } read) p.Inside.Add(read);
        }
        if (app.Source == "uwp") return; // Windows keeps a Store app's files to itself
        if (app.Name != app.Original) p.Fact(Tr("원래 이름", "Original name"), app.Original);
        p.Fact(Tr("폴더", "Folder"), Path.GetDirectoryName(app.Target ?? app.Path) is { Length: > 0 } folder ? Short(folder) : null);
    }

    /// One of the windows of `app`, a result: going to it is a use of the app, and where it is gone by now the app is
    /// gone to as Enter does.
    private ResultItem AppWindow(OpenWindow window, ResultItem app)
    {
        var tile = FromWindow(window);
        if (window.OtherDesktop) tile.Title = $"{OtherDesktop}  {tile.Title}";
        tile.Run = () =>
        {
            if (GoTo(window.Handle) != WindowAnswer.Gone) Usage.Touch(app.Id);
            else app.Run?.Invoke();
        };
        return tile;
    }

    /// null: none to show.
    private Section? AppFiles(AppEntry app, List<AppRecents.Opened> files, int shown)
    {
        var s = new Section(Tr("최근에 연 파일", "Recent Files"));
        s.Items.AddRange(files.Select(f => FromOpened(app, f)).Where(i => !HiddenResults.Has(i.Id)).Take(shown));
        return s.Items.Count > 0 ? s : null;
    }

    /// A file last opened in `app`: opened in it again, also where Windows opens its kind with another program. A Store
    /// app names no program to hand the file to: there it opens as its kind does.
    private ResultItem FromOpened(AppEntry app, AppRecents.Opened file)
    {
        var item = FromPath(file.Path, false);
        item.Tip = item.Subtitle; // the whole folder
        item.Subtitle = FolderText.End(item.Subtitle ?? "");
        item.Accessory = file.At is { } at ? Ago(at) : null;
        if (item.Run is not { } open || app is not { Target: { } program, Arguments: null } || !program.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return item;
        item.Run = () =>
        {
            if (AppRecents.OpensKind(program, Path.GetExtension(file.Path)))
            {
                open();
                return;
            }
            Usage.Touch(item.Id);
            Launch.Open(program, $"\"{file.Path}\"");
        };
        return item;
    }

    /// When an app or command was last used through Bloom; a short value beside a label, a sentence on its own.
    private static string? LastUsed(string id, bool brief = false)
    {
        if (!Usage.Current.Items.TryGetValue(id, out var used) || used.Last <= 0) return null;
        var at = DateTimeOffset.FromUnixTimeMilliseconds(used.Last).LocalDateTime;
        if (brief) return WhenAt(at);
        return at.Date == DateTime.Today ? Tr($"오늘 {at:HH:mm}에 사용했습니다", $"Last used today at {at:HH:mm}")
            : at.Date == DateTime.Today.AddDays(-1) ? Tr($"어제 {at:HH:mm}에 사용했습니다", $"Last used yesterday at {at:HH:mm}")
            : Tr($"{Day(at)}에 사용했습니다", $"Last used on {Day(at)}");
    }
}
