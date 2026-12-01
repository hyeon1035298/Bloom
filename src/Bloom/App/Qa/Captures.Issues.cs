using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Bloom.Core;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.App;

/// `--qa-set issues`: Bloom Lens with its 9th action (구글 이미지 검색), a search with Alt held (the rows' digits), the
/// typed "n " shortcut before and after its site icon arrives (a real fetch from search.naver.com), and a made-up
/// bookmark found in the root list. The rows of each in issues.txt. Dark only: the look is the usual rows'.
internal static partial class Captures
{
    private static async Task IssueScreens(Host host, Launcher w, string dir)
    {
        Theme.Apply("dark");
        var log = new StringBuilder();
        void Rows(string what) => log.AppendLine(what + ": " + string.Join(" | ", w.ResultIdsForQa()));

        // a 160 × 90 area of two colours as the Lens area
        int lw = 160, lh = 90;
        var px = new byte[lw * lh * 4];
        for (int i = 0; i < lw * lh; i++) (px[i * 4], px[i * 4 + 1], px[i * 4 + 2], px[i * 4 + 3]) = i % lw < lw / 2 ? ((byte)0x9E, (byte)0x7A, (byte)0xFF, (byte)255) : ((byte)0x40, (byte)0x30, (byte)0x2A, (byte)255);
        host.SetLensForQa(new Ocr.ScreenRect(-32000, -32000, lw, lh), px);
        await Shot(w, dir, "issues-1-lens", Mode.Lens, "");
        Rows("lens");

        await Shot(w, dir, "issues-2-alt", Mode.Root, En ? "settings" : "설정", 700); // a typed sample, not the app's words: no Tr
        log.AppendLine("numbered: " + w.ShowNumbersForQa(true));
        await Snap(w, dir, "issues-2-alt");
        w.ShowNumbersForQa(false);
        Rows("alt");
        await Shot(w, dir, "issues-2b-alt-calc", Mode.Root, "12*3", 700); // the calculator's card takes no digit
        log.AppendLine("numbered with calc: " + w.ShowNumbersForQa(true));
        await Snap(w, dir, "issues-2b-alt-calc");
        w.ShowNumbersForQa(false);

        Quicklinks.Upsert(Quicklinks.New("Naver", "https://search.naver.com/search.naver?query={query}", "n"));
        await Shot(w, dir, "issues-3-n-before", Mode.Root, "n ", 300);
        await Task.Delay(4000); // the icon is fetched meanwhile, and the list drawn again
        await Shot(w, dir, "issues-4-n-after", Mode.Root, "n ", 500);
        Rows("n");
        log.AppendLine("icon file: " + File.Exists(Path.Combine(Browser.Favicons.Dir, "search.naver.com.png")));

        string folder = Path.Combine(dir, "bookmarks-qa", "Default");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "Bookmarks"), """
            {"roots":{"bookmark_bar":{"name":"Bar","type":"folder","children":[
              {"name":"Work","type":"folder","children":[{"name":"Bloom QA 북마크 예시","type":"url","url":"https://github.com/hyeon1035298/Bloom"}]}]}}}
            """);
        Settings.Current.BookmarkFolders.Add(Path.GetDirectoryName(folder)!);
        Browser.Bookmarks.Forget();
        Browser.Bookmarks.All(); // read on a worker: the search shows the list once it is in
        await Task.Delay(1500);
        await Shot(w, dir, "issues-5-bookmark", Mode.Root, "qa 북마크", 700);
        Rows("bookmark");
        File.WriteAllText(Path.Combine(dir, "issues.txt"), log.ToString());
    }
}
