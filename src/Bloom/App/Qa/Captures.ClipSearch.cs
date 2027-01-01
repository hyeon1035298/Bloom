using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Bloom.Core;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.App;

internal static partial class Captures
{
    /// clip-search: what is found has its preview beside it. A program with its windows and the files opened in it, a setting of
    /// Windows with the others of its page, and a price with its tax.
    private static Task SearchClip(Host host, Launcher w, string dir) => OnMadeUpHome(host, w, dir, "clip-search", async (_, check) =>
    {
        var app = host.Apps.Apps.FirstOrDefault(a => a is { Source: "lnk", Name: "Google Chrome" });
        check("Chrome is on this PC", app is not null);
        if (app is null) return;
        var s = Settings.Current;
        string[] titles = [Said("전시 일정 정리", "Exhibition schedule"), Said("견적 비교표", "Quote comparison")];
        var windows = titles.Select((title, i) => new OpenWindow { Handle = new IntPtr(i + 1), Title = title, App = app.Name, AppId = app.AppId, Exe = app.Target, Match = new MatchTarget(title, [app.Name]) }).ToList();
        string work = Said(@"C:\작업\2026 전시", @"C:\Work\Exhibition 2026");
        List<AppRecents.Opened> opened =
        [
            new(work + Said(@"\견적\견적서 3차.pdf", @"\Quotes\Third quote.pdf"), DateTime.Now.AddDays(-1)),
            new(work + Said(@"\안내\전시 안내.pdf", @"\Guides\Exhibition guide.pdf"), DateTime.Now.AddDays(-3)),
            new(work + Said(@"\일정\납품 일정.pdf", @"\Plans\Delivery plan.pdf"), DateTime.Now.AddDays(-9)),
        ];
        bool wasInRoot = s.WindowsInRoot;
        try
        {
            host.Apps.KeepForQa(a => a.Id == app.Id); // none of the others this PC has
            await KnowIcon(dir, ".pdf");
            Theme.Apply("dark");
            OpenWindows.SetForQa(windows);
            AppRecents.SetForQa(_ => opened);
            WindowPictures.SetForQa(h => DrawnWindow((int)h.ToInt64()));
            Usage.Current.Items[app.Id] = new Usage.Entry { Count = 1, Last = new DateTimeOffset(DateTime.Today.AddHours(9).AddMinutes(12)).ToUnixTimeMilliseconds() };
            (s.WindowsInRoot, s.HomeSidebarHidden) = (true, true);
            ClipNotes();
            using var stage = LauncherStage(w, 1040, 640);
            SetClipHome(14, ("usage", 0, 12, 4), ("notes", 0, 4, 5), ("timers", 4, 4, 5), (Home.SystemKey, 8, 4, 5), ("week", 0, 12, 5));
            const string typed = "chrome";
            string setting = Said("디스플레이", "display"), price = Said("330만원 부가세", "3300 usd vat");

            // all of it once before, so that nothing is looked up while the clip waits for it
            if (En) SetProcessPreferredUILanguages(ByName, "en-US\0", out uint _); // Windows' names of its settings too
            WindowsSettings.Load(() => { });
            foreach (string text in new[] { typed, setting, price[..price.LastIndexOf(' ')], price, setting }) // the sum alone asks for the exchange rates
            {
                w.Go(Mode.Root, text);
                await Task.Delay(1500);
            }
            w.Go(Mode.Root, "");
            w.Refresh(true);
            await Task.Delay(600);

            using var clip = Film(stage, dir, "search");
            await clip.Hold(0.5);
            await clip.Type(typed, w.SetTextForQa, 11);
            await clip.Hold(1.5);
            w.MoveForQa(1);
            await clip.Hold(0.7);
            w.MoveForQa(1);
            await clip.Hold(0.9);
            await clip.Type(setting, w.SetTextForQa, 9);
            await clip.Hold(1.8);
            await clip.Type(price, w.SetTextForQa, 9);
            await clip.Hold(1.9);
            await Finish(clip, check);
        }
        finally
        {
            OpenWindows.SetForQa(null);
            AppRecents.SetForQa(null);
            WindowPictures.SetForQa(null);
            s.WindowsInRoot = wasInRoot;
        }
    });

    private const uint ByName = 8; // MUI_LANGUAGE_NAME

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool SetProcessPreferredUILanguages(uint flags, string languages, out uint count);
}
