using System.Collections.Generic;
using System.IO;
using Bloom.Clip;
using Bloom.Native;
using Bloom.Search;

namespace Bloom.App;

/// The rows of 더보기 for the file itself: opened with a program picked from Windows' list, and put on the clipboard as
/// Explorer puts it there.
internal sealed partial class Engine
{
    /// Into what one does with a file or folder (PathSteps): the other programs before the rest, the file before its path.
    private void AddFileItself(List<ActionItem> list, string path, bool folder)
    {
        if (!RowDrag.IsDrive(path))
            list.Insert(list.FindIndex(a => a.Keys == "Ctrl+Shift+C"), new ActionItem
            {
                Title = folder ? Tr("폴더 복사", "Copy folder") : Tr("파일 복사", "Copy file"),
                Keys = "Ctrl+C",
                Glyph = G.Copy,
                Run = () =>
                {
                    bool copied = Launch.CopyFile(path);
                    if (host.Window is { IsShowing: true } window)
                    {
                        string done = folder ? Tr("폴더 복사 완료", "Folder copied") : Tr("파일 복사 완료", "File copied");
                        window.ShowToast(Launch.Copied(copied, done));
                    }
                    else if (!copied)
                        Notices.Result(false, folder ? Tr("폴더 복사", "Copy folder") : Tr("파일 복사", "Copy file"), Launch.Copied(false, ""), null);
                },
            });
        // a program is started and a shortcut leads elsewhere: neither is opened with another program
        if (!folder && Path.GetExtension(path).ToLowerInvariant() is not (".exe" or ".msi" or ".lnk" or ".url" or ".appref-ms"))
            list.Insert(0, OpenWith(() => path));
    }

    /// A copied picture, under its readable name; null for anything else copied.
    private static ActionItem? ClipOpenWith(ClipEntry e) => e is { Kind: "image", Image: not null } ? OpenWith(() => NamedPicture.Of(e)) : null;

    private static ActionItem OpenWith(System.Func<string?> file) => new()
    {
        Title = Tr("다른 프로그램으로 열기…", "Open with another program…"),
        Glyph = G.NewWindow,
        Run = () =>
        {
            if (file() is { } path) OpenWithDialog.Show(path);
        },
    };
}
