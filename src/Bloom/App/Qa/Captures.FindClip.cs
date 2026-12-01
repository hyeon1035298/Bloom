using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using Bloom.Core;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.App;

/// findclip: the frames of 1.8.0's picture (tools\whatsnew\pack.py packs them). "n" then a space brings the Naver
/// shortcut with its site icon, a search is typed after it, then a made-up bookmark is found by typing, and Alt held
/// shows the digits of the rows Alt+1…9 run. Run with --demo (nothing of this PC shows); the site icon is fetched from
/// naver.com before the first frame. Writes findclip-<lang>\f0000.png… and meta.json.
internal static partial class Captures
{
    private const int FindFps = 10;

    private static async Task FindClipScreens(Host host, Launcher w, string dir)
    {
        string l = En ? "en" : "ko";
        string frames = Path.Combine(dir, "findclip-" + l);
        Directory.CreateDirectory(frames);
        Theme.Apply("dark");

        // a shortcut on n (made here: a fresh data folder may have none) and its icon, kept before recording
        if (!Quicklinks.Current.Items.Exists(q => q.Keyword == "n"))
            Quicklinks.Upsert(Quicklinks.New(En ? "Naver Search" : "네이버 검색", "https://search.naver.com/search.naver?query={query}", "n"));
        Browser.Favicons.Cached("https://search.naver.com/");
        for (int i = 0; i < 40 && Browser.Favicons.Cached("https://search.naver.com/", fetch: false) is null; i++) await Task.Delay(250);

        // the sample's words are the picture's, not the app's: no Tr
        string marks = Path.Combine(dir, "findclip-bookmarks-" + l, "Chrome", "Default"); // the row names the folder: "Chrome"
        Directory.CreateDirectory(marks);
        string title = En ? "Bloom release notes" : "Bloom 릴리스 노트", folder = En ? "Projects" : "프로젝트";
        File.WriteAllText(Path.Combine(marks, "Bookmarks"), "{\"roots\":{\"bookmark_bar\":{\"name\":\"Bar\",\"type\":\"folder\",\"children\":[{\"name\":\"" + folder
            + "\",\"type\":\"folder\",\"children\":[{\"name\":\"" + title + "\",\"type\":\"url\",\"url\":\"https://github.com/hyeon1035298/Bloom/releases\"}]}]}}}");
        Settings.Current.BookmarkFolders.Clear();
        Settings.Current.BookmarkFolders.Add(Path.GetDirectoryName(marks)!);
        Browser.Bookmarks.Forget();
        Browser.Bookmarks.All();
        await Task.Delay(1500); // read on a worker

        int n = 0;
        async Task Hold(int count)
        {
            for (int i = 0; i < count; i++)
                await w.Dispatcher.InvokeAsync(() => w.Capture(Path.Combine(frames, $"f{n++:0000}.png")), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        }
        async Task Type(string text, int each, int last)
        {
            var steps = Prefixes(text); // a syllable or a letter at a time
            for (int i = 0; i < steps.Length; i++)
            {
                w.Go(Mode.Root, steps[i]);
                await Task.Delay(400); // the list settles (late results come in)
                await Hold(i == steps.Length - 1 ? last : each);
            }
        }

        w.Go(Mode.Root, "");
        await Task.Delay(400);
        await Hold(6);
        await Type("n ", 4, 14);
        await Type(En ? "n weather" : "n 날씨", 2, 10);
        await Type(En ? "release notes" : "릴리스 노트", 2, 12);
        w.ShowNumbersForQa(true);
        await Hold(16);
        w.ShowNumbersForQa(false);
        await Hold(6);
        File.WriteAllText(Path.Combine(frames, "meta.json"), "{\"fps\":" + FindFps.ToString(CultureInfo.InvariantCulture) + "}");
    }

    private static string[] Prefixes(string text)
    {
        var list = new string[text.Length];
        for (int i = 0; i < text.Length; i++) list[i] = text[..(i + 1)];
        return list;
    }
}
