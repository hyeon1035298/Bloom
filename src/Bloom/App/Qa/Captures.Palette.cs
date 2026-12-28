using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Bloom.Core;
using Bloom.Ui;

namespace Bloom.App;

/// palette: Bloom Lens with 7 컬러 팔레트 and the palette made of a drawn poster (no screen, nothing personal) — the first
/// swatch picked, another picked (its gradients), 9 colours, 색 추출 중, 전체 복사's choices, a drawn app window's palette opened again
/// from the history (its white background once), the colour view with the palettes kept — at a small 760 × 476 and
/// at 1100 × 700, dark and light; the screen picker's lens and keys; a palette collected in a screen pick and the colour
/// view's contrast with the previous colour (PickedScreens); the drawing bar with its palette button; the picture 전체 복사 › 팔레트 이미지 makes;
/// the poster's palette in each order with the order's choices open (OrderScreens); and
/// palette.txt (each palette's colours, its HEX list and CSS variables, the same twice, the time taken; the drawing bar's
/// with the pen's stroke in it). Nothing is copied.
internal static partial class Captures
{
    private static async Task PaletteScreens(Host host, Launcher w, string dir)
    {
        string l = En ? "en" : "ko";
        var log = new StringBuilder();
        var app = AppMock(dir);
        var poster = Poster(dir);
        foreach (var (name, (px, pw, ph)) in new[] { ("poster", poster), ("app window", app) })
        {
            var clock = Stopwatch.StartNew();
            var palette = PaletteExtract.From(px, pw, ph);
            clock.Stop();
            bool same = palette.SequenceEqual(PaletteExtract.From(px.ToArray(), pw, ph));
            var colors = palette.ConvertAll(x => x.Color);
            log.AppendLine($"{name} {pw}×{ph}: {clock.Elapsed.TotalMilliseconds:0.0} ms, the same again: {same}");
            foreach (var c in palette) log.AppendLine($"  {ColorBook.Hex(c.Color)}  {c.Share:P1}");
            log.AppendLine(ColorBook.HexList(colors)).AppendLine(ColorBook.CssVariables(colors)).AppendLine();
        }
        await File.WriteAllTextAsync(Path.Combine(dir, $"{l}-palette.txt"), log.ToString());

        // the app window first (kept in the history), then the poster as the area the Lens menu is about
        host.SetLensForQa(new Ocr.ScreenRect(-32000, -32000, app.w, app.h), app.px);
        await host.LensDo("palette");
        var appPalette = host.Palette!.Saved;
        host.SetLensForQa(new Ocr.ScreenRect(-32000, -32000, poster.w, poster.h), poster.px);
        ColorBook.Add(Color.FromRgb(0xD1, 0x49, 0x5B));
        double width = w.Width, height = w.Height;
        foreach (var (sw, sh) in new[] { (760, 476), (1100, 700) })
        {
            w.Width = sw;
            w.Height = sh;
            foreach (string theme in new[] { "dark", "light" })
            {
                Theme.Apply(theme);
                string p = $"{l}-{theme}-{sw}x{sh}-";
                await Shot(w, dir, p + "p01-lens-menu", Mode.Lens, "", 800);
                await host.LensDo("palette"); // the same Lens copy: its palette stays one entry in the history
                await Task.Delay(400);
                await Snap(w, dir, p + "p02-palette");
                host.PickSwatch(2, false);
                await Snap(w, dir, p + "p03-picked");
                await host.SetPaletteCount(9);
                await Snap(w, dir, p + "p04-nine");
                host.Palette!.Busy = true; // how a slow making-again looks (a big Lens copy read the first time)
                w.Refresh(true);
                await Snap(w, dir, p + "p04b-busy");
                host.Palette.Busy = false;
                await host.SetPaletteCount(PaletteExtract.DefaultCount);
                w.Refresh(true, "palette:copy");
                w.RunSelected(null); // 전체 복사's choices; none is run
                await Snap(w, dir, p + "p05-copy-all");
                w.CloseActionsForQa();
                host.OpenPalette(appPalette); // from the history: its Lens copy makes it again
                await Task.Delay(400);
                await Snap(w, dir, p + "p06-app-window");
                await Shot(w, dir, p + "p07-color-view", Mode.Color, "", 600);
                w.ScrollForQa(5000); // its foot: 최근 팔레트
                await Snap(w, dir, p + "p07b-color-view-palettes");
            }
        }
        // the most swatches (10) at the least width: their HEX and RGB still fit
        w.Width = 760;
        w.Height = 476;
        Theme.Apply("dark");
        int[] board = { 0xFFFFFF, 0xF6EFE4, 0xD1495B, 0xF2A541, 0xC4D5D2, 0x8EE6E0, 0xD9C8FF, 0xFFB347, 0x9CC58A, 0xB86BD9, 0xFDD835, 0x3B82F6 };
        var many = Drawn(dir, "palette-board.png", 390, 120, dc =>
        {
            for (int i = 0, x = 0; i < board.Length; x += (board.Length - i) * 5, i++) dc.DrawRectangle(Fill(board[i]), null, new Rect(x, 0, (board.Length - i) * 5, 120));
        });
        host.SetLensForQa(new Ocr.ScreenRect(-32000, -32000, many.w, many.h), many.px);
        await host.LensDo("palette");
        await Task.Delay(400);
        await host.SetPaletteCount(PaletteExtract.MaxCount);
        await Snap(w, dir, $"{l}-dark-760x476-p10-ten");
        w.Width = width;
        w.Height = height;

        // 전체 복사 › 팔레트 이미지: the picture itself, written to a file instead of the clipboard
        host.SetLensForQa(new Ocr.ScreenRect(-32000, -32000, poster.w, poster.h), poster.px);
        await host.LensDo("palette");
        Png(PaletteViews.Picture(host.Palette!.Shown.ConvertAll(x => x.Color)), Path.Combine(dir, $"{l}-p08-palette-image.png"));
        await OrderScreens(host, w, dir, l);

        // 화면에서 색 찍기: its lens with the card and its keys, drawn over the poster (the overlay itself covers every screen)
        await PickLensShot(dir, l, poster);
        await PickedScreens(host, w, dir, l);

        // 화면 캡처's drawing bar: the palette button between AI and 저장
        var shot = BitmapSource.Create(app.w, app.h, 96, 96, PixelFormats.Bgra32, null, app.px, app.w * 4);
        var room = new Size(900, 460);
        var canvas = new Canvas { Width = room.Width, Height = room.Height, Background = new SolidColorBrush(Color.FromRgb(0x3A, 0x4A, 0x63)) };
        var sel = new Rect(120, 40, app.w, app.h);
        var image = new System.Windows.Controls.Image { Source = shot, Width = app.w, Height = app.h };
        Canvas.SetLeft(image, sel.X);
        Canvas.SetTop(image, sel.Y);
        canvas.Children.Add(image);
        var layer = new Ocr.DrawLayer(canvas, sel, room, _ => { });
        layer.AddForQa("pen", 0, new Point(250, 214), new Point(300, 196), new Point(350, 214));
        canvas.Measure(room);
        canvas.Arrange(new Rect(room));
        canvas.UpdateLayout();
        await Task.Delay(50);
        var rtb = new RenderTargetBitmap(1350, 690, 144, 144, PixelFormats.Pbgra32);
        rtb.Render(canvas);
        Png(rtb, Path.Combine(dir, $"{l}-p09-draw-bar.png"));
        // the bar's palette is made of the picture with the ink in it (the red stroke)
        var inked = PaletteExtract.From(layer.Merge(app.px, app.w, app.h), app.w, app.h, 8);
        await File.AppendAllTextAsync(Path.Combine(dir, $"{l}-palette.txt"), "app window with the pen's stroke, 8 asked: " + string.Join(" ", inked.Select(x => $"{ColorBook.Hex(x.Color)} {x.Share:P1}")) + "\n");
    }

    /// The poster's palette, 7 colours with the third picked, in each order (SwatchOrder) at 1100 × 700 and 760 × 476,
    /// dark (p14-…); the order control's choices open over it (p14e); the picture 팔레트 이미지 makes in each order
    /// (p14-…-image.png); and each order's HEX list and CSS variables in palette.txt. The order is set back after.
    private static async Task OrderScreens(Host host, Launcher w, string dir, string l)
    {
        double width = w.Width, height = w.Height;
        string before = Settings.Current.PaletteOrder;
        var log = new StringBuilder();
        Theme.Apply("dark");
        try
        {
            await host.SetPaletteCount(7);
            host.PickSwatch(2, false);
            foreach (var (sw, sh) in new[] { (1100, 700), (760, 476) })
            {
                w.Width = sw;
                w.Height = sh;
                foreach (string order in SwatchOrder.All)
                {
                    host.SetPaletteOrder(order);
                    await Snap(w, dir, $"{l}-dark-{sw}x{sh}-p14-{order}");
                }
                host.SetPaletteOrder(SwatchOrder.Kept);
                await Task.Delay(100); // the order set back has laid the header out again
                w.UpdateLayout();
                var control = Descendants(w).OfType<FrameworkElement>().FirstOrDefault(e => e.Tag as string == PaletteViews.OrderTag);
                w.Choose(Tr("색 순서", "Color order"), host.Engine.OrderChoices(host.Palette!), control); // as the header's control opens it
                await Snap(w, dir, $"{l}-dark-{sw}x{sh}-p14e-order-choices");
                w.CloseActionsForQa();
            }
            foreach (string order in SwatchOrder.All)
            {
                host.SetPaletteOrder(order);
                var colors = host.Palette!.Shown.ConvertAll(x => x.Color);
                Png(PaletteViews.Picture(colors), Path.Combine(dir, $"{l}-p14-{order}-image.png"));
                log.AppendLine($"{order} (steps {SwatchOrder.Steps(colors):0.000}), picked {ColorBook.Hex(host.Palette.Shown[host.Palette.Selected].Color)}")
                    .AppendLine(ColorCodes.HexList(colors)).AppendLine(ColorCodes.CssVariables(colors)).AppendLine();
            }
            await File.AppendAllTextAsync(Path.Combine(dir, $"{l}-palette.txt"), "\norders of the poster's 7:\n" + log);
        }
        finally
        {
            host.SetPaletteOrder(before);
            w.Width = width;
            w.Height = height;
        }
    }

    /// A pick of several colours as it ends (Host.KeepPicked; its HEX list is caught, not copied): the palette view on it
    /// (p12), then the colour view on a colour with the one picked before it, their contrast on the stage (p13), at
    /// 1100 × 700, 760 × 700 and 760 × 476, dark.
    private static async Task PickedScreens(Host host, Launcher w, string dir, string l)
    {
        double width = w.Width, height = w.Height;
        var prior = Search.Launch.SetClipboard;
        Search.Launch.SetClipboard = _ => { };
        Theme.Apply("dark");
        try
        {
            host.KeepPicked(new[] { Color.FromRgb(0xD1, 0x49, 0x5B), Color.FromRgb(0xF2, 0xA5, 0x41), Color.FromRgb(0x7F, 0xB7, 0xBE), Color.FromRgb(0x2E, 0x29, 0x4E) });
            var saved = host.Palette!.Saved;
            foreach (var (sw, sh) in new[] { (1100, 700), (760, 700), (760, 476) })
            {
                w.Width = sw;
                w.Height = sh;
                string p = $"{l}-dark-{sw}x{sh}-";
                host.OpenPalette(saved);
                await Task.Delay(400);
                await Snap(w, dir, p + "p12-picked-palette");
                ColorBook.Add(Color.FromRgb(0x2E, 0x3A, 0x59));
                ColorBook.Add(Color.FromRgb(0xE0, 0x5A, 0x8A));
                await Shot(w, dir, p + "p13-previous-contrast", Mode.Color, "", 600);
            }
        }
        finally
        {
            Search.Launch.SetClipboard = prior;
            w.Width = width;
            w.Height = height;
        }
    }

    /// The screen picker's parts alone (Ocr\PickLens.cs, Ocr\PickKeys.cs) over the poster on a made-up desk: the keys at the
    /// top with 3 lit and Shift+click (three colours collected, so Esc ends), a lens where the house's wall meets the hill
    /// with its card on the right (3 × 3 sampled) and the three collected under it, and one on the sun's edge with its card
    /// flipped to the left (1 × 1). Written as p11-pick-lens.png at 150%.
    private static async Task PickLensShot(string dir, string l, (byte[] px, int w, int h) poster)
    {
        const double W = 900, H = 600, PosterX = 160, PosterY = 90, Scale = 1.5;
        var picture = BitmapSource.Create(poster.w, poster.h, 96, 96, PixelFormats.Bgra32, null, poster.px, poster.w * 4);
        var desk = new Canvas { Width = W, Height = H, Background = new SolidColorBrush(Color.FromRgb(0x24, 0x2A, 0x36)) };
        var image = new System.Windows.Controls.Image { Source = picture, Width = poster.w, Height = poster.h };
        Canvas.SetLeft(image, PosterX);
        Canvas.SetTop(image, PosterY);
        desk.Children.Add(image);
        var keys = new Ocr.PickKeys(new[] { 1, 3, 5 }, true);
        keys.Sample(3);
        keys.Collecting(true);
        keys.Root.Width = double.NaN;
        var top = new Grid { Width = W };
        top.Children.Add(keys.Root);
        desk.Children.Add(top);
        // (tip x, tip y) on the poster, the sample size, the card flipped, the colours collected before it
        var held = new[] { Color.FromRgb(0xF2, 0xA5, 0x41), Color.FromRgb(0x7F, 0xB7, 0xBE), Color.FromRgb(0x3C, 0x6E, 0x71) };
        foreach (var (x, y, sample, flip, collected) in new[] { (100, 232, 3, false, held), (352, 47, 1, true, System.Array.Empty<Color>()) })
        {
            int span = 11, mult = 10, reach = sample / 2, n = 0;
            var block = new byte[sample * sample * 4];
            for (int dy = -reach; dy <= reach; dy++)
                for (int dx = -reach; dx <= reach; dx++, n++)
                    System.Array.Copy(poster.px, ((y + dy) * poster.w + x + dx) * 4, block, n * 4, 4);
            var lens = new Ocr.PickLens(picture) { Flipped = flip };
            lens.View(span, mult, sample);
            lens.Collected(collected);
            lens.Show(new Rect(x - span / 2, y - span / 2, span, span), Ocr.PixelAverage.Of(block, sample * sample));
            lens.Root.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Canvas.SetLeft(lens.Root, PosterX + x - lens.LensMiddle(flip));
            Canvas.SetTop(lens.Root, PosterY + y + 22);
            desk.Children.Add(lens.Root);
        }
        desk.Measure(new Size(W, H));
        desk.Arrange(new Rect(0, 0, W, H));
        desk.UpdateLayout();
        await Task.Delay(50);
        var rtb = new RenderTargetBitmap((int)(W * Scale), (int)(H * Scale), 96 * Scale, 96 * Scale, PixelFormats.Pbgra32);
        rtb.Render(desk);
        Png(rtb, Path.Combine(dir, $"{l}-p11-pick-lens.png"));
    }

    /// A small poster drawn as the picked area: paper, a sun, two hills, a house — flat colours with soft edges.
    private static (byte[] px, int w, int h) Poster(string dir)
    {
        const int W = 480, H = 300;
        return Drawn(dir, "palette-poster.png", W, H, dc =>
        {
            dc.DrawRectangle(Fill(0xF6EFE4), null, new Rect(0, 0, W, H));
            dc.DrawEllipse(Fill(0xF2A541), null, new Point(352, 104), 58, 58);
            dc.DrawGeometry(Fill(0x7FB7BE), null, Geometry.Parse("M0,206 C120,150 250,168 480,186 L480,300 L0,300 Z"));
            dc.DrawGeometry(Fill(0x3C6E71), null, Geometry.Parse("M0,248 C150,204 300,226 480,236 L480,300 L0,300 Z"));
            dc.DrawRectangle(Fill(0xD1495B), null, new Rect(92, 176, 78, 58));
            dc.DrawGeometry(Fill(0x2E294E), null, Geometry.Parse("M84,178 L131,140 L178,178 Z"));
            dc.DrawRectangle(Fill(0xEDAE49), null, new Rect(120, 200, 20, 34));
        });
    }

    /// A plain app window drawn as an area: white, a light side panel, dark and grey lines of text, a blue button, a pink badge.
    private static (byte[] px, int w, int h) AppMock(string dir)
    {
        const int W = 420, H = 260;
        return Drawn(dir, "palette-app.png", W, H, dc =>
        {
            dc.DrawRectangle(Fill(0xFFFFFF), null, new Rect(0, 0, W, H));
            dc.DrawRectangle(Fill(0xE9ECEF), null, new Rect(0, 0, 104, H));
            for (int i = 0; i < 5; i++) dc.DrawRoundedRectangle(Fill(0xADB5BD), null, new Rect(16, 24 + i * 24, 72, 8), 4, 4);
            dc.DrawRoundedRectangle(Fill(0x343A40), null, new Rect(128, 24, 200, 14), 4, 4);
            for (int i = 0; i < 4; i++) dc.DrawRoundedRectangle(Fill(0x868E96), null, new Rect(128, 56 + i * 20, 250 - i * 30, 8), 4, 4);
            dc.DrawRoundedRectangle(Fill(0x3B82F6), null, new Rect(128, 196, 116, 36), 8, 8);
            dc.DrawEllipse(Fill(0xF06595), null, new Point(388, 32), 14, 14);
        });
    }

    private static (byte[] px, int w, int h) Drawn(string dir, string file, int width, int height, System.Action<DrawingContext> draw)
    {
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen()) draw(dc);
        var rtb = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        var px = new byte[width * height * 4];
        rtb.CopyPixels(px, width * 4, 0); // opaque, so premultiplied = straight
        Png(rtb, Path.Combine(dir, file));
        return (px, width, height);
    }

    private static SolidColorBrush Fill(int rgb) => new(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
}
