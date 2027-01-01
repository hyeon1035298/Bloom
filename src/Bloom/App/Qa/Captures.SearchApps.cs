using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Bloom.Core;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.App;

/// The search set's app with windows open and files opened in it, all made up: two windows, then four of which one is
/// minimized and one gives no picture; and files whose folders are longer than their rows.
internal static partial class Captures
{
    private static async Task SearchAppScreens(Host host, Launcher w, string dir, string look)
    {
        // a browser of this PC's, for its icon and all four steps, else any program (Host.WindowsOwn keeps the known ones)
        if (host.Apps.Apps.Where(a => a.Source == "lnk").OrderByDescending(a => a.Name is "Microsoft Edge" or "Google Chrome").FirstOrDefault() is not { } app) return;
        var s = Settings.Current;
        bool wasInRoot = s.WindowsInRoot;
        string[] titles = [Tr("전시 일정 정리", "Exhibition schedule"), Tr("견적 비교표", "Quote comparison"), Tr("회의 메모", "Meeting notes"), Tr("받은 편지함", "Inbox")];
        OpenWindow Window(int at, bool minimized = false) => new()
        {
            Handle = new IntPtr(at + 1),
            Title = titles[at],
            App = app.Name,
            AppId = app.AppId,
            Exe = app.Target,
            Minimized = minimized,
            Match = new MatchTarget(titles[at], [app.Name]),
        };
        string work = Tr(@"C:\작업\2026 전시", @"C:\Work\Exhibition 2026");
        var opened = new List<AppRecents.Opened>
        {
            new(work + Tr(@"\자료\견적\견적서 3차.pdf", @"\Documents\Quotes\Third quote.pdf"), DateTime.Now.AddDays(-1)),
            new(work + Tr(@"\자료\안내\전시 안내.pdf", @"\Documents\Guides\Exhibition guide.pdf"), DateTime.Now.AddDays(-3)),
            new(work + Tr(@"\일정\납품 일정.pdf", @"\Plans\Delivery plan.pdf"), DateTime.Now.AddDays(-9)),
        };
        await KnowIcon(dir, ".pdf");
        AppRecents.SetForQa(_ => opened);
        WindowPictures.SetForQa(h => h.ToInt64() == 4 ? null : DrawnWindow((int)h.ToInt64()));
        Usage.Current.Items[app.Id] = new Usage.Entry { Count = 1, Last = new DateTimeOffset(DateTime.Today.AddHours(9).AddMinutes(12)).ToUnixTimeMilliseconds() };
        s.WindowsInRoot = true;
        try
        {
            async Task Show(string name, List<OpenWindow> windows)
            {
                OpenWindows.SetForQa(windows);
                w.Go(Mode.Root, app.Name);
                await Task.Delay(450);
                await Snap(w, dir, $"{look}-{name}");
            }
            await Show("app-windows", [Window(0), Window(1)]);
            await Show("app-four", [Window(0), Window(1), Window(2, minimized: true), Window(3)]);
            string deep = work + Tr(@"\자료\2차 수정\디자인 시안\인쇄용 최종 파일 모음\참고 이미지와 글", @"\Documents\Second revision\Design drafts\Final files for print\Reference pictures and texts");
            var files = new Section(Tr("파일", "File"));
            foreach (string name in new[] { Tr("견적서 3차.pdf", "Third quote.pdf"), Tr("전시장 입구에 세울 안내판 문구 최종.pdf", "Final words for the sign at the entrance of the hall.pdf") })
                files.Items.Add(host.Engine.FromPath(Path.Combine(deep, name), false));
            files.Items.Add(host.Engine.FromPath(work + Tr(@"\자료\견적", @"\Documents\Quotes"), true));
            w.QaRender([files]);
            await Snap(w, dir, $"{look}-long-folders");
        }
        finally
        {
            OpenWindows.SetForQa(null);
            AppRecents.SetForQa(null);
            WindowPictures.SetForQa(null);
            s.WindowsInRoot = wasInRoot;
        }
    }

    /// Windows' icon for a kind of file, from an empty one: the made-up files are nowhere on the disk to ask it of.
    private static async Task KnowIcon(string dir, string ext)
    {
        string file = Path.Combine(dir, "icon" + ext);
        await File.WriteAllTextAsync(file, "");
        var known = new TaskCompletionSource();
        Icons.Request("ext:" + ext, file, _ => known.TrySetResult());
        Icons.Request("folder:", dir, _ => { });
        await known.Task;
    }

    /// A made-up window: a bar, a column at its left and lines of text, in the theme's own greys, `kind` apart from another.
    private static RenderTargetBitmap DrawnWindow(int kind)
    {
        const int wide = 640, high = 360, bar = 34;
        var drawing = new DrawingVisual();
        using (var d = drawing.RenderOpen())
        {
            void Box(Brush fill, double x, double y, double width, double height) => d.DrawRoundedRectangle(fill, null, new Rect(x, y, width, height), 4, 4);
            d.DrawRectangle(Theme.P.Popup, null, new Rect(0, 0, wide, high));
            d.DrawRectangle(Theme.P.TileOn, null, new Rect(0, 0, wide, bar));
            Box(Theme.P.TextFaint, 14, 13, 90 + (kind * 20), 8);
            int column = kind % 2 == 0 ? 0 : 150;
            if (column > 0) d.DrawRectangle(Theme.P.Tile, null, new Rect(0, bar, column, high - bar));
            Box(Theme.P.TextDim, column + 30, bar + 28, 180, 16);
            for (int i = 0; i < 9; i++) Box(Theme.P.Track, column + 30, bar + 70 + (i * 26), (wide - column - 60) * (0.6 + (((i * 7) + kind) % 5 * 0.1)), 10);
        }
        var picture = new RenderTargetBitmap(wide, high, 96, 96, PixelFormats.Pbgra32);
        picture.Render(drawing);
        picture.Freeze();
        return picture;
    }
}
