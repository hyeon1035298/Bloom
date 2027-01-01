using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Bloom.Ocr;
using Bloom.Ui;

namespace Bloom.App;

/// draw: 화면 캡처 on a made-up desktop (DeskPick). Picking: a window lit (d09), the whole monitor (d10), a dragged area
/// (d11). The picked area with its handles and the bar (d01), with 캡처 바로 저장 (d06), with the tools and a drawing (d12),
/// above an area at the bottom of a small screen (d02), inside a full-screen one (d13), a capture drawn on again (d14).
/// Then the merged picture that is copied (d03) and the settings rows for the saved captures (d04, d05, d07, d08).
internal static partial class Captures
{
    /// drawmarks: the editable area, its final picture on a pin, and a small area drawn on
    /// again at the right edge of a 125% monitor. Nothing comes from a real screen.
    private static async Task DrawMarks(Host host, Launcher w, string dir)
    {
        if (!Core.Demo.On) throw new InvalidOperationException("The drawmarks set needs --demo.");
        var settings = Core.Settings.Current;
        var was = (settings.UiStyle, DeskScale);
        try
        {
            var preferences = new DrawPreferences("arrow", 0, 1, 1, 1, ToolsOpen: true);
            var page = new Rect(54, 122, 520, 244);
            foreach (var (style, theme) in DrawnLooks)
            {
                settings.UiStyle = style;
                UiStyle.RaiseChanged();
                Theme.Apply(theme);
                string path = Path.Combine(dir, $"{Core.Lang.Code}-{style}-{theme}-");
                DeskScale = 2;
                var desk = DeskDrawing();
                var (view, board) = await DeskPick(desk, Desk, preferences, b =>
                {
                    DeskDrag(b, page);
                    var layer = b.Drawing!;
                    layer.AddForQa("number", 0, new Point(470, 64)); // below the pin's hover buttons
                    layer.AddShapeForQa("arrow", 0, new Point(448, 60), new Point(En ? 417 : 349, 42));
                    layer.AddForQa("number", 2, new Point(469, 210));
                    layer.AddShapeForQa("arrow", 2, new Point(448, 200), new Point(402, 168));
                    layer.AddShapeForQa("mosaic", 0, new Point(26, 14), new Point(184, 63));
                    layer.AddShapeForQa("mosaic", 0, new Point(218, 80), new Point(508, 143));
                    layer.Use("number");
                });
                Png(DeskPicture(view, Desk), path + "tools.png");
                var at = DeskPixels(page);
                var pixels = ScreenGrab.Crop(desk, at.X, at.Y, at.Width, at.Height);
                var picture = board.Drawing!.FinishPick(at, pixels, "pin");
                var shot = host.KeepPick(picture);
                Png(BitmapSource.Create(at.Width, at.Height, 96, 96, PixelFormats.Bgra32, null, picture.Bgra, at.Width * 4), path + "capture.png");
                var pin = new PinWindow(host, shot);
                var sample = pin.Sample();
                (sample.Width, sample.Height) = (page.Width, page.Height);
                SaveFloatSheet(path + "pin.png", sample);
                pin.Close();

                DeskScale = 1.25;
                var small = new Size(672, 496);
                var fixedArea = DeskPixels(new Rect(268, 128, 300, 216));
                var (again, _) = await DeskPick(DeskDrawing(), small, preferences, b =>
                {
                    var layer = b.Drawing!;
                    layer.AddForQa("number", 0, new Point(254, 22));
                    layer.AddShapeForQa("arrow", 0, new Point(234, 28), new Point(En ? 199 : 136, 50));
                    layer.AddShapeForQa("mosaic", 0, new Point(4, 68), new Point(292, 140));
                }, fixedArea);
                Png(DeskPicture(again, small), path + "again.png");
            }
        }
        finally
        {
            (settings.UiStyle, DeskScale) = was;
            UiStyle.RaiseChanged();
            Theme.Apply(settings.Theme);
        }
    }

    private static async Task DrawScreens(Host host, Launcher w, string dir)
    {
        string l = En ? "en" : "ko";
        var desk = DeskDrawing();
        var small = new Size(800, 470);
        var page = new Rect(54, 122, 520, 244);
        var preferences = DrawPreferences.Capture() with { Tool = "pen", PenColor = 0, PenSize = 1, QuickSave = false, ToolsOpen = false };

        async Task<PickBoard> Shot(string name, Size room, DrawPreferences with, Action<PickBoard> act, ScreenRect? laid = null)
        {
            var (view, board) = await DeskPick(desk, room, with, act, laid);
            Png(DeskPicture(view, room), Path.Combine(dir, $"{l}-{name}.png"));
            return board;
        }
        void Point(PickBoard board, double x, double y) => board.Move((int)(x * DeskScale), (int)(y * DeskScale));

        await Shot("d09-pick-window", Desk, preferences, b => Point(b, 300, 270));
        await Shot("d10-pick-screen", Desk, preferences, b => Point(b, 700, 60));
        await Shot("d11-pick-drag", Desk, preferences, b =>
        {
            b.Press((int)(page.X * DeskScale), (int)(page.Y * DeskScale));
            Point(b, page.Right, page.Bottom);
        });
        await Shot("d01-draw-bar", Desk, preferences, b => DeskDrag(b, page));
        await Shot("d06-draw-bar-quicksave", Desk, preferences with { QuickSave = true }, b => DeskDrag(b, page));
        await Shot("d02-draw-bar-above", small, preferences with { ToolsOpen = true }, b => DeskDrag(b, new Rect(54, 200, 520, 262)));
        await Shot("d13-draw-bar-inside", small, preferences with { ToolsOpen = true }, b => DeskDrag(b, new Rect(small)));
        var at = DeskPixels(page);
        await Shot("d14-draw-on", Desk, preferences, _ => { }, at);
        var drawn = await Shot("d12-draw-tools", Desk, preferences, b =>
        {
            DeskDrag(b, page);
            var layer = b.Drawing!;
            layer.AddForQa("mark", 1, new Point(226, 86), new Point(480, 86));
            layer.AddShapeForQa("rect", 2, new Point(12, 6), new Point(206, 230));
            layer.AddShapeForQa("line", 3, new Point(226, 212), new Point(318, 212));
            // once around the date and a little on, as a hand closes it
            layer.AddForQa("pen", 0, [.. Enumerable.Range(0, 28).Select(i => new Point(302 - (98 - i * 0.3) * Math.Cos(i * Math.PI / 12.5), 163 - (17 - i * 0.1) * Math.Sin(i * Math.PI / 12.5)))]);
        });

        var merged = drawn.Drawing!.Merge(ScreenGrab.Crop(desk, at.X, at.Y, at.Width, at.Height), at.Width, at.Height);
        Png(BitmapSource.Create(at.Width, at.Height, 96, 96, PixelFormats.Bgra32, null, merged, at.Width * 4), Path.Combine(dir, $"{l}-d03-merged.png"));

        // 설정 › Bloom Lens › 캡처 저장본: the folder row (count · size) and 모두 삭제, found by searching
        host.SetLensForQa(at, merged);
        var sw = new SettingsWindow(host) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000, ShowActivated = false };
        sw.Show();
        sw.Filter(Tr("캡처 저장본", "saved captures"));
        await Task.Delay(350);
        await sw.Dispatcher.InvokeAsync(() => sw.Capture(Path.Combine(dir, $"{l}-d04-settings-saved.png")), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        await QuickSaveCheck(host, sw, dir, l, new LensShot(at, merged, host.LastLens!.Png, DateTime.Now));
        sw.Close();
        // 모두 삭제 empties the folder of this QA data dir (never the user's)
        int gone = host.ClearLensFiles();
        await File.WriteAllTextAsync(Path.Combine(dir, $"{l}-d05-cleared.txt"), $"deleted {gone}, left {Host.LensFiles().count}");
    }

    /// 캡처 바로 저장: its two settings rows (d07), then 저장 into a folder under `dir`: the Lens copy twice (the second gets
    /// its own name), the pixels when that copy is gone, and a folder that can't be made. The files and the cards: d08.
    private static async Task QuickSaveCheck(Host host, SettingsWindow sw, string dir, string l, LensShot shot)
    {
        var s = Core.Settings.Current;
        string folder = Path.Combine(dir, l + "-saved");
        (s.CaptureQuickSave, s.CaptureFolder) = (true, folder);
        sw.Filter(Tr("캡처 바로 저장", "Save captures right away"));
        await Task.Delay(350);
        sw.Page("tools");
        await Task.Delay(350);
        await sw.Dispatcher.InvokeAsync(() => sw.Capture(Path.Combine(dir, $"{l}-d07-settings-quicksave.png")), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        var picture = BitmapSource.Create(shot.Rect.Width, shot.Rect.Height, 96, 96, PixelFormats.Bgra32, null, shot.Bgra, shot.Rect.Width * 4);
        Notices.QaResults = new();
        await host.SaveCapture(shot, picture, null);
        await host.SaveCapture(shot, picture, null);
        await host.SaveCapture(shot with { Png = Path.Combine(dir, "gone.png") }, picture, null);
        s.CaptureFolder = Path.Combine(shot.Png, "not-a-folder");
        await host.SaveCapture(shot, picture, null);
        var lines = new System.Collections.Generic.List<string>(Notices.QaResults);
        Notices.QaResults = null;
        foreach (var f in new DirectoryInfo(folder).GetFiles()) lines.Add($"{f.Name} {f.Length}");
        await File.WriteAllLinesAsync(Path.Combine(dir, $"{l}-d08-quicksave.txt"), lines);
        (s.CaptureQuickSave, s.CaptureFolder) = (false, null);
    }

    private static void Png(BitmapSource picture, string file)
    {
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(picture));
        using var fs = File.Create(file);
        enc.Save(fs);
    }
}
