using System.Collections.Generic;
using System.Linq;

namespace Bloom.Browser;

/// One picture of a site icon in a Chromium browser's Favicons database: its row, its width in pixels and the kind of
/// icon it belongs to (1 the page's favicon, 2 and 4 touch icons, 8 a web app manifest's).
internal readonly record struct FaviconBitmap(long Id, int Width, int IconType)
{
    private const int FaviconType = 1;

    /// The picture a row shows: the page's own favicon when there is one (what the browser shows beside the bookmark;
    /// touch icons are drawn as app tiles), the smallest at least `px` wide, else the widest (shrunk it stays sharp,
    /// enlarged it blurs). Null when there is none.
    public static FaviconBitmap? Pick(IReadOnlyCollection<FaviconBitmap> all, int px)
    {
        var usable = all.Where(b => b.Width > 0).ToList();
        if (usable.Any(b => b.IconType == FaviconType)) usable.RemoveAll(b => b.IconType != FaviconType);
        if (usable.Count == 0) return null;
        return usable.Where(b => b.Width >= px).OrderBy(b => b.Width).ThenBy(b => b.Id).Cast<FaviconBitmap?>().FirstOrDefault()
            ?? usable.OrderByDescending(b => b.Width).ThenBy(b => b.Id).First();
    }
}
