using Bloom.Browser;
using Bloom.Search;

namespace Bloom.Ui;

/// A site's icon arrived (Favicons.Fetched): the rows on screen for that site take it where they are, so the list is
/// not drawn again (late file results, the selection and the scroll stay as they are).
internal sealed partial class Launcher
{
    public void TakeSiteIcons()
    {
        foreach (var r in rows)
        {
            string? png = r.Item?.Data switch
            {
                Quicklink l => Favicons.Cached(l.Plain),
                Bookmark b => Favicons.Cached(b.Url, fetch: false),
                _ => null,
            };
            if (png is not null && r.Item!.Icon.ShellPath != png) r.SetIcon(IconSpec.Thumb(png));
        }
    }
}
