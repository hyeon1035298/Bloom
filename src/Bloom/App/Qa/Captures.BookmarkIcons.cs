using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Bloom.Core;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.App;

/// `--qa-set bookmarkicons`, with --demo (no browser of this PC is read) and a --data folder whose settings list a
/// 북마크 폴더 holding a Chromium profile (Bookmarks and Favicons): the bookmarks found by typing "qa", dark and light,
/// once their icons are read; then the rows without them, and the same rows after the icons are read again (taken in
/// place, the list not drawn again). bookmarkicons.txt lists each row with the icon file it shows.
internal static partial class Captures
{
    private static async Task BookmarkIconScreens(Host host, Launcher w, string dir)
    {
        var log = new StringBuilder();
        Browser.Bookmarks.All();
        for (int i = 0; i < 40 && (Browser.Bookmarks.All().Count == 0 || !Browser.Bookmarks.All().Any(b => Browser.BookmarkIcons.For(b.Url) is not null)); i++) await Task.Delay(250);
        log.AppendLine("bookmarks: " + Browser.Bookmarks.All().Count);
        foreach (string theme in new[] { "dark", "light" })
        {
            Theme.Apply(theme);
            await Shot(w, dir, "bookmarkicons-" + theme, Mode.Root, "qa", 700); // a typed sample, not the app's words: no Tr
            log.AppendLine(theme + ": " + string.Join(" | ", w.ResultIdsForQa().Zip(w.RowIconsForQa(), (id, icon) => id + " → " + icon)));
        }

        Theme.Apply("dark");
        Browser.BookmarkIcons.ForgetForQa();
        await Shot(w, dir, "bookmarkicons-before", Mode.Root, "qa", 700);
        log.AppendLine("before: " + string.Join(" | ", w.RowIconsForQa()));
        Browser.Bookmarks.Forget();
        Browser.Bookmarks.All(); // read again on a worker: BookmarkIcons.Changed, the rows on screen take their icons
        await Task.Delay(1500);
        await Snap(w, dir, "bookmarkicons-after");
        log.AppendLine("after (no new search): " + string.Join(" | ", w.RowIconsForQa()));
        File.WriteAllText(Path.Combine(dir, "bookmarkicons.txt"), log.ToString());
    }
}
