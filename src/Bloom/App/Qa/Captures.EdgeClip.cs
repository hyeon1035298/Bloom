using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Bloom.Ui;

namespace Bloom.App;

/// edgeclip: the frames of 바뀐 점's picture for 설정 > 애드온 > 작업표시줄's monitor map (tools\whatsnew\pack.py packs
/// them): three made-up monitors, the pointer moves the main one's taskbar to the top, the upright one's to the left and
/// the third one's to the right, then Windows대로 gives every taskbar back to Windows, held, and back to the start. Writes
/// edgeclip-<lang>\f0000.png… and meta.json.
internal static partial class Captures
{
    private const double EdgeWidth = 600; // the line's width in DIPs, a settings page's

    private static async Task EdgeClipScreens(Host host, Launcher w, string dir)
    {
        string l = En ? "en" : "ko";
        string frames = Path.Combine(dir, "edgeclip-" + l);
        Directory.CreateDirectory(frames);
        // the sample's names are the picture's, not the app's: no Tr
        string Name(int n) => (En ? "Monitor " : "모니터 ") + n;
        var screens = new (string id, string name, bool primary, Rect bounds)[]
        {
            ("upright", Name(2), false, new Rect(-1080, -300, 1080, 1920)),
            ("main", Name(1), true, new Rect(0, 0, 2560, 1440)),
            ("third", Name(3), false, new Rect(2560, 180, 1920, 1080)),
        };
        // each move: the monitor, the edge it goes to, when the pointer sets off, gets there and clicks (seconds)
        var moves = new (string id, int edge, double from, double at, double click)[]
        {
            ("main", 1, 0.5, 1.3, 1.8),
            ("upright", 3, 2.3, 3.1, 3.6),
            ("third", 4, 4.1, 4.9, 5.4),
        };
        const double chipFrom = 6.4, chipAt = 7.2, chipClick = 7.6, back = 8.8, end = 9.2;

        int EdgeAt(string id, double t) => t >= chipClick ? 2 : moves.LastOrDefault(m => m.id == id && t >= m.click) is { id: not null } m ? m.edge : 2;

        (Grid page, MonitorMap map, ToggleKey chip) Scene(double t)
        {
            var map = new MonitorMap(screens.Select(s => new MonitorMap.Screen(s.id, s.name, s.primary, s.bounds, EdgeAt(s.id, t))).ToList(), null);
            var chip = new ToggleKey(TaskbarMap.OptionLabel("pill.edge", "windows")!, t >= chipClick) { VerticalAlignment = VerticalAlignment.Top };
            var line = SettingsView.EdgeMapLine(Tr("화면의 어디에", "Position on screen"), Tr("모니터의 가장자리를 누르면 작업표시줄이 그쪽으로 옮겨집니다", "Click a monitor's edge to move its taskbar there"), chip, map);
            // the row's own padding, inside the page's margin
            var page = new Grid { Width = EdgeWidth, Background = Theme.P.Solid };
            page.Children.Add(new Border { Padding = new Thickness(20, 14, 20, 20), Child = line });
            page.Measure(new Size(EdgeWidth, double.PositiveInfinity));
            page.Arrange(new Rect(page.DesiredSize));
            page.UpdateLayout();
            return (page, map, chip);
        }

        // where the pointer goes, in the page's DIPs: near the edge a move takes the taskbar to, the chip's middle
        var (first, firstMap, firstChip) = Scene(0);
        Point Near(string id, int edge)
        {
            var r = firstMap.TileForQa(id);
            var p = edge switch
            {
                1 => new Point(r.X + r.Width / 2, r.Y + r.Height * 0.12),
                3 => new Point(r.X + r.Width * 0.2, r.Y + r.Height / 2),
                4 => new Point(r.Right - r.Width * 0.2, r.Y + r.Height / 2),
                _ => new Point(r.X + r.Width / 2, r.Bottom - r.Height * 0.12),
            };
            return firstMap.TranslatePoint(p, first);
        }
        var r0 = firstMap.TileForQa("main");
        var start = firstMap.TranslatePoint(new Point(r0.X + r0.Width / 2, r0.Y + r0.Height * 0.7), first);
        var chipAtPoint = firstChip.TranslatePoint(new Point(firstChip.ActualWidth / 2, firstChip.ActualHeight / 2 + 4), first);
        var stops = new List<(double from, double at, Point to)> { (0, 0, start) };
        stops.AddRange(moves.Select(m => (m.from, m.at, Near(m.id, m.edge))));
        stops.Add((chipFrom, chipAt, chipAtPoint));

        Point PointerAt(double t)
        {
            var here = stops[0].to;
            foreach (var (from, at, to) in stops.Skip(1))
            {
                if (t < from) break;
                here = t >= at ? to : Lerp(here, to, Ease((t - from) / (at - from)));
            }
            return here;
        }

        BitmapSource At(double t)
        {
            var (page, map, _) = Scene(t);
            // the edge the pointer rests near shows its faint bar until the click
            if (moves.FirstOrDefault(m => t >= m.at && t < m.click) is { id: not null } resting)
            {
                map.HoverForQa(resting.id, resting.edge);
                page.UpdateLayout();
            }
            var overlay = new Canvas { Width = page.ActualWidth, Height = page.ActualHeight };
            Pointer(overlay, PointerAt(t));
            var all = new Grid();
            all.Children.Add(page);
            all.Children.Add(overlay);
            var size = new Size(page.ActualWidth, page.ActualHeight);
            all.Measure(size);
            all.Arrange(new Rect(size));
            all.UpdateLayout();
            var rtb = new RenderTargetBitmap((int)Math.Round(size.Width * ClipScale), (int)Math.Round(size.Height * ClipScale), 96 * ClipScale, 96 * ClipScale, PixelFormats.Pbgra32);
            rtb.Render(all);
            return rtb;
        }

        var opening = At(0);
        var last = At(back);
        int count = (int)Math.Round(end * ClipFps);
        for (int i = 0; i < count; i++)
        {
            double t = (double)i / ClipFps;
            var picture = t < back ? At(t) : Blend(last, opening, (t - back) / (end - back));
            Png(picture, Path.Combine(frames, $"f{i:0000}.png"));
            await Task.Delay(1);
        }
        await File.WriteAllTextAsync(Path.Combine(frames, "meta.json"), $"{{\"fps\": {ClipFps}, \"count\": {count}}}");
    }

    /// The mouse pointer: Windows' arrow, light with a dark rim, its tip at `at`.
    private static void Pointer(Canvas canvas, Point at)
    {
        var arrow = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M0,0 L0,17 L4.2,13.2 L7,19.6 L9.8,18.4 L7.1,12.2 L12.6,12.2 Z"),
            Fill = new SolidColorBrush(Color.FromRgb(0xF4, 0xF4, 0xF5)),
            Stroke = new SolidColorBrush(Color.FromRgb(0x20, 0x20, 0x24)),
            StrokeThickness = 1.2,
            StrokeLineJoin = PenLineJoin.Round,
        };
        Canvas.SetLeft(arrow, at.X);
        Canvas.SetTop(arrow, at.Y);
        canvas.Children.Add(arrow);
    }
}
