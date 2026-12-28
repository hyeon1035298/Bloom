using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Bloom.Core;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.App;

/// The cards of Bloom Lens and of a waiting job, part of `--qa-set notices`: a capture (an ordinary one, a tall and a very
/// wide one), a read text and a wait, at the four sizes; then a capture and a reading done for real on made-up
/// pictures, told by Notices itself. The PC's clipboard is not touched and captures go to a folder of the run's.
internal static partial class Captures
{
    private static async Task NoticeCardScreens(Host host, Launcher w, string dir, string l)
    {
        var s = Settings.Current;
        var was = (s.CaptureQuickSave, s.CaptureFolder, s.OcrCopy, Notices.Quiet, Launch.SetClipboard);
        var log = new StringBuilder();
        string shots = Path.Combine(dir, Tr("작업 사진", "Work pictures"));
        Directory.CreateDirectory(shots);
        object? put = null;
        Launch.SetClipboard = data => put = data;
        Notices.Quiet = true;
        (s.CaptureQuickSave, s.CaptureFolder, s.OcrCopy) = (true, shots, true);
        var nw = new NoticeWindow { Offscreen = true };
        try
        {
            Task Snap(string name) => nw.Dispatcher.InvokeAsync(() => nw.Capture(Path.Combine(dir, $"{l}-{name}.png")), DispatcherPriority.ApplicationIdle).Task;
            async Task One(string name, Notice n)
            {
                nw.Clear();
                nw.Add(n);
                await Task.Delay(300);
                await Snap(name);
            }
            var poster = MadeUpCapture(520, 244);
            var shot = Shot(poster, dir);
            string there = Path.Combine(Paths.Screenshots, "Bloom.png");
            var read = new Ocr.OcrOutput(Tr("12월 5일부터 2월 28일까지\n\n월요일은 쉽니다\n입장은 마감 한 시간 전까지", "December 5 to February 28\n\nClosed on Mondays\nLast entry one hour before closing"), [], "ko");
            var waits = SampleWaiting("Claude Code", Tr("빌드 스크립트 정리", "Tidy the build script"), "qa");
            foreach (string theme in new[] { "dark", "light" })
            {
                Theme.Apply(theme);
                s.NoticeSize = "m";
                await One($"{theme}-c1-capture", host.CopiedCard(shot, poster, there));
                await One($"{theme}-c2-text", host.TextCard(read, true));
                await One($"{theme}-c3-wait", waits);
            }
            Theme.Apply("dark");
            var (tall, wide) = (MadeUpCapture(420, 1500), MadeUpCapture(1700, 180));
            nw.Clear();
            nw.Add(host.CopiedCard(Shot(tall, dir), tall, there));
            nw.Add(host.CopiedCard(Shot(wide, dir), wide, null)); // not saved: no folder
            nw.Add(host.SavedCard(shot, poster, Path.Combine(shots, "Bloom.png")));
            nw.Add(waits with { Detail = null, Key = "qa-none" }); // nothing known of what it waits for
            await Task.Delay(300);
            await Snap("dark-c4-shapes");
            foreach (string size in new[] { "s", "l", "xl" })
            {
                s.NoticeSize = size;
                nw.Clear();
                nw.Add(host.CopiedCard(shot, poster, there));
                nw.Add(host.TextCard(read, true));
                nw.Add(waits);
                await Task.Delay(300);
                await Snap("dark-c5-size-" + size);
            }
            s.NoticeSize = "m";

            // what the Lens does with an area, from the pixels to the card
            Notices.QaResults = [];
            Task Told(string name) => w.Dispatcher.InvokeAsync(() => Notices.CaptureForQa(Path.Combine(dir, $"{l}-dark-{name}.png")), DispatcherPriority.ApplicationIdle).Task;
            w.Dismiss();
            host.SetLensForQa(new Ocr.ScreenRect(40, 40, 520, 244), Pixels(poster));
            await host.LensDo("capture");
            await Task.Delay(300);
            await Told("c6-told-capture");
            log.AppendLine($"capture: files {Directory.GetFiles(shots).Length}, on the clipboard {string.Join(' ', ((DataObject)put!).GetFormats(false))}");
            w.Summon(host.Opt.Display, Mode.Lens); // from the Lens list: the launcher is open
            var words = MadeUpText(read.Text);
            host.SetLensForQa(new Ocr.ScreenRect(40, 40, words.PixelWidth, words.PixelHeight), Pixels(words));
            put = null;
            await host.LensDo("text");
            await Task.Delay(300);
            await Told("c7-told-text");
            log.AppendLine($"text: launcher open {w.IsShowing}, copied {(put as string)?.Replace("\n", " / ", StringComparison.Ordinal) ?? "nothing"}");
            var card = host.TextCard(read, true);
            Notices.Own(card);
            card.Buttons![2].Run(); // 한 줄로 복사
            await Task.Delay(300);
            await Told("c8-told-one-line");
            log.AppendLine($"one line: {put}");
            var blank = BitmapSource.Create(300, 120, 96, 96, PixelFormats.Bgra32, null, Enumerable.Repeat((byte)0xF0, 300 * 120 * 4).ToArray(), 300 * 4);
            host.SetLensForQa(new Ocr.ScreenRect(40, 40, 300, 120), Pixels(blank));
            await host.LensDo("text");
            await Task.Delay(300);
            await Told("c9-told-nothing");
            log.AppendLine($"nothing read: launcher open {w.IsShowing}");
            card.Click!(); // the whole text
            await Task.Delay(300);
            log.AppendLine($"a click: launcher open {w.IsShowing}, view {w.Mode}, lines {OcrText.FirstLines(host.LastOcr!.Text, 9).Count}");
            var pins = host.CopiedCard(host.LastLens!, blank, null);
            log.AppendLine($"buttons without a saved file: {string.Join(", ", pins.Buttons!.Select(b => b.Text))}");
            pins.Buttons![1].Run(); // 화면에 고정
            log.AppendLine($"pinned windows: {Application.Current.Windows.OfType<Ocr.PinWindow>().Count()}");
            foreach (var pin in Application.Current.Windows.OfType<Ocr.PinWindow>().ToList()) pin.Close();
            foreach (string told in Notices.QaResults) log.AppendLine("told: " + told.Replace("\n", " / ", StringComparison.Ordinal));
        }
        catch (Exception e)
        {
            log.AppendLine("failed: " + e);
        }
        finally
        {
            nw.Close();
            Notices.QaResults = null;
            (s.CaptureQuickSave, s.CaptureFolder, s.OcrCopy, Notices.Quiet, Launch.SetClipboard) = was;
            await File.WriteAllTextAsync(Path.Combine(dir, "cards.txt"), log.ToString());
        }
    }

    private static LensShot Shot(BitmapSource picture, string dir) =>
        new(new Ocr.ScreenRect(40, 40, picture.PixelWidth, picture.PixelHeight), Pixels(picture), Path.Combine(dir, "none.png"), DateTime.Now);

    private static byte[] Pixels(BitmapSource picture)
    {
        var px = new byte[picture.PixelWidth * picture.PixelHeight * 4];
        new FormatConvertedBitmap(picture, PixelFormats.Bgra32, null, 0).CopyPixels(px, picture.PixelWidth * 4, 0);
        return px;
    }

    /// A made-up page: a poster at the left, a heading and lines of text beside it.
    private static BitmapSource MadeUpCapture(int width, int height) => MadeUpPicture(width, height, dc =>
    {
        double poster = Math.Min(180, width * 0.4);
        dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(0x32, 0x35, 0x5C), Color.FromRgb(0xB0, 0x6A, 0x72), 90), null, new Rect(0, 10, poster, 222));
        dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(0xF2, 0xB2, 0x7C)), null, new Point(poster / 2, 130), 48, 48);
        dc.DrawText(PageWords(Tr("빛의 온도", "The warmth of light"), 26, FontWeights.SemiBold), new Point(poster + 28, 24));
        for (int y = 80; y < height - 20; y += 26)
            dc.DrawText(PageWords(Tr("해가 짧은 계절에 만난 빛 열두 점을 모았습니다", "Twelve lights met in the season of short days"), 15, FontWeights.Normal), new Point(poster + 28, y));
    });

    private static BitmapSource MadeUpText(string text) => MadeUpPicture(620, 260, dc => dc.DrawText(PageWords(text, 26, FontWeights.Normal), new Point(24, 20)));

    private static FormattedText PageWords(string text, double size, FontWeight weight) =>
        new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(Theme.Sans, FontStyles.Normal, weight, FontStretches.Normal), size, new SolidColorBrush(Color.FromRgb(0x26, 0x26, 0x2B)), 1);

    private static BitmapSource MadeUpPicture(int width, int height, Action<DrawingContext> draw)
    {
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0xF6, 0xF6, 0xF7)), null, new Rect(0, 0, width, height));
            draw(dc);
        }
        var bmp = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(dv);
        bmp.Freeze();
        return bmp;
    }
}
