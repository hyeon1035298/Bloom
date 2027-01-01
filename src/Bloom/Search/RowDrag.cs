using System;
using System.Collections.Generic;
using System.IO;
using Bloom.Clip;
using Bloom.Native;

namespace Bloom.Search;

/// What a result is dragged out of the launcher as (Ui\Controls\RowDragOut.cs). A program goes as a link, the way a Start
/// menu entry does: on the taskbar Windows pins it, on the desktop it makes a shortcut. A file, a folder and what was
/// copied (files, a picture) go as themselves, and a copy of them is all that is offered: no drop moves what is the user's.
internal static class RowDrag
{
    /// What a drop may do with it (ShellDrag.Copy, ShellDrag.Link); 0: the row stays. Asked of every row of every list,
    /// so nothing is looked up on the disk.
    public static uint Offered(ResultItem item) => item switch
    {
        { DragPath: not null } => ShellDrag.Link,
        { Data: RecentCapture } => ShellDrag.Copy,
        { Kind: ItemKind.File or ItemKind.Folder, Data: string path } when !IsDrive(path) => ShellDrag.Copy,
        { Kind: ItemKind.Folder, Data: SysEntry e } when SystemItems.PathOf(e) is not null &&
            (e.Target.StartsWith("shell:", System.StringComparison.Ordinal) || CanCopy(e.Target)) => ShellDrag.Copy,
        { Data: ClipEntry { Kind: "files", Files: { } files } } when files.Exists(CanCopy) => ShellDrag.Copy,
        { Data: ClipEntry { Kind: "image", Image: not null } } => ShellDrag.Copy,
        _ => 0,
    };

    /// The shell paths of what goes along, as the drag begins.
    public static IReadOnlyList<string> Paths(ResultItem item) => item switch
    {
        { DragPath: { } program } => [program],
        { Data: RecentCapture picture } when picture.Current() => [picture.File],
        { Data: string path } => [path],
        // Windows may redirect a known folder to a drive root. Resolve it only when dragging and check again.
        { Kind: ItemKind.Folder, Data: SysEntry e } when SystemItems.PathOf(e)?.Invoke() is { } path && CanCopy(path) => [path],
        { Data: ClipEntry { Files: { } files } } => files.FindAll(CanCopy),
        { Data: ClipEntry { Image: not null } picture } when NamedPicture.Of(picture) is { } file => [file],
        _ => [],
    };

    /// A drive, or a share of a server: opened, never copied as a whole.
    public static bool IsDrive(string path)
    {
        // A redirected folder ending in "." or ".." can also name the whole volume.
        var trimmed = path.AsSpan().TrimEnd("\\/");
        return Path.GetDirectoryName(trimmed).IsEmpty || Path.GetFileName(trimmed) is "." or "..";
    }

    private static bool CanCopy(string path) => !string.IsNullOrEmpty(path) && !IsDrive(path);
}
