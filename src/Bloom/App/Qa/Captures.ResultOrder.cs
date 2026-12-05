using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using Bloom.Core;
using Bloom.Ui;

namespace Bloom.App;

/// `--qa-set resultorder`, with --demo (no browser of this PC is read: the bookmarks come from a profile the set writes
/// into the capture folder): 북마크 moved above 결과 in 검색 결과 순서, "chrome" typed (the Chrome app and the
/// bookmarks match it) with the Alt digits shown, and 설정 › 런처 scrolled to the 검색 결과 순서 group; in the default
/// style and in 이슬, dark. resultorder.txt lists the rows of each search. The order, the bookmark folders, the style
/// and the theme are put back afterwards.
internal static partial class Captures
{
    private static async Task ResultOrderScreens(Host host, Launcher w, string dir)
    {
        if (!Demo.On)
        {
            File.WriteAllText(Path.Combine(dir, "error.txt"), "--qa-set resultorder needs --demo: the browsers of this PC stay unread");
            return;
        }
        var log = new StringBuilder();
        string profile = Path.Combine(dir, "Edge", "Default"); // the rows name their browser by this folder (one "chrome" leaves unmatched)
        Directory.CreateDirectory(profile);
        File.WriteAllText(Path.Combine(profile, "Bookmarks"), """
            {"roots":{"bookmark_bar":{"name":"Bar","type":"folder","children":[
              {"name":"Chrome 웹 스토어","type":"url","url":"https://chromewebstore.google.com/"},
              {"name":"Chrome 출시 소식","type":"url","url":"https://chromereleases.googleblog.com/"},
              {"name":"Chrome 개발자 도구 문서","type":"url","url":"https://developer.chrome.com/docs/devtools"}]}}}
            """);
        var s = Settings.Current;
        string style = s.UiStyle;
        var order = s.ResultOrder;
        var folders = s.BookmarkFolders.ToList();
        s.BookmarkFolders.Add(Path.GetDirectoryName(profile)!);
        Browser.Bookmarks.Forget();
        Browser.Bookmarks.All(); // read on a worker: the search shows them once they are in
        for (int i = 0; i < 40 && Browser.Bookmarks.All().Count == 0; i++) await Task.Delay(250);
        ResultOrder.MoveTo(ResultOrder.Bookmarks, 0);
        log.AppendLine("order: " + string.Join(",", ResultOrder.Current()));
        TrafficLights.LitForQa = true; // 이슬's window buttons as in the window in front
        try
        {
            Theme.Apply("dark");
            foreach (string key in new[] { UiStyle.DefaultKey, UiStyle.DewKey })
            {
                s.UiStyle = key;
                UiStyle.RaiseChanged();
                string p = $"resultorder-{key}-dark";
                w.Go(Mode.Root, "chrome"); // a typed sample, not the app's words: no Tr
                await Task.Delay(900);
                log.AppendLine($"{p} numbered: {w.ShowNumbersForQa(true)}");
                await Snap(w, dir, p + "-1-launcher");
                w.ShowNumbersForQa(false);
                log.AppendLine($"{p} rows: " + string.Join(" | ", w.ResultIdsForQa()));

                var sw = new SettingsWindow(host) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000, ShowActivated = false, Height = 900 };
                sw.Show();
                sw.Page("launcher");
                await Task.Delay(350);
                sw.GroupForQa(Tr("검색 결과 순서", "Search Result Order"));
                await Task.Delay(250);
                await SaveSettings(sw, Path.Combine(dir, p + "-2-settings.png"));
                sw.Close();
            }
        }
        finally
        {
            TrafficLights.LitForQa = false;
            s.ResultOrder = order;
            s.BookmarkFolders = folders;
            s.UiStyle = style;
            Settings.Save();
            Browser.Bookmarks.Forget();
            Theme.Apply(s.Theme);
            UiStyle.RaiseChanged();
        }
        File.WriteAllText(Path.Combine(dir, "resultorder.txt"), log.ToString());
    }
}
