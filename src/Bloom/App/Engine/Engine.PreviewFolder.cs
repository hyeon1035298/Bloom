using System;
using System.IO;
using System.Linq;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.App;

/// The preview of a file or folder. A folder shows what changed in it last: that tells two of one name apart, and the file
/// that was just saved or downloaded is often what one looks for.
internal sealed partial class Engine
{
    private const int FolderRows = 8;

    /// A demo may show its own sample files, never the contents of this PC's folders.
    internal bool MayPreviewPath(string path)
    {
        if (!Demo.On) return true;
        if (!Paths.IsDev || !Path.IsPathFullyQualified(path)) return false;
        return Inside(Paths.Data) || host.Opt.CaptureDir is { Length: > 0 } dir && Inside(dir);

        bool Inside(string root)
        {
            string relative = Path.GetRelativePath(root, path);
            return !Path.IsPathRooted(relative) && relative != ".." && !relative.StartsWith(@"..\", StringComparison.Ordinal);
        }
    }

    /// Reads the disk: called on a worker (ResultItem.ReadDetail).
    private Search.Detail PathDetail(string path, bool folder, long size = -1, DateTime? modified = null)
    {
        if (!MayPreviewPath(path)) return new Search.Detail();
        var d = Search.Detail.ForPath(path, folder, size, modified);
        if (!folder || Search.Detail.IsAway(path) || FolderLook.Of(path, FolderRows) is not { } look) return d;
        d.Add(Tr("항목", "Items"), look.More ? Tr($"{look.Count:#,0}개 이상", $"{look.Count:#,0} or more") : Tr($"{look.Count:#,0}개", $"{look.Count:#,0}"));
        d.Inside = Latest(look, Tr("최근에 바뀐 항목", "Changed Last"));
        return d;
    }

    /// What changed last in a folder, as rows that open; null: it is empty.
    private Section? Latest(FolderLook look, string title)
    {
        var s = new Section(title);
        s.Items.AddRange(look.Latest.Select(e =>
        {
            var item = FromPath(e.Path, e.Folder);
            item.Subtitle = null; // all stand in the folder shown
            item.Accessory = WhenBrief(e.Changed);
            return item;
        }));
        return s.Items.Count > 0 ? s : null;
    }
}
