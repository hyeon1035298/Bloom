using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Bloom.Core;
using Bloom.Ocr;
using Bloom.Ui;

namespace Bloom.App;

internal static partial class Captures
{
    /// clip-lens: 화면 캡처 on the made-up desktop (DeskPick). A window is picked with a click and its corner pulled, an arrow,
    /// two numbers and a mosaic go on it, and it is copied, which the card at the corner tells.
    private static Task LensClip(Host host, Launcher w, string dir) => OnMadeUpHome(host, w, dir, "clip-lens", async (_, check) =>
    {
        double was = DeskScale;
        // the overlay in a window of its own off the screen: what is in none takes no pointer
        var window = new Window { WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, SizeToContent = SizeToContent.WidthAndHeight, Left = -32000, Top = -32000, ShowActivated = false, ShowInTaskbar = false };
        var nw = new NoticeWindow { Offscreen = true };
        try
        {
            Theme.Apply("dark");
            window.Show();
            DeskScale = VisualTreeHelper.GetDpi(window).DpiScaleX;
            var desk = DeskDrawing();
            using var stage = new ClipStage(Desk.Width, Desk.Height, new ImageBrush(desk));
            var (view, board) = await DeskPick(desk, Desk, new DrawPreferences("pen", 0, 1, 1, 1, ToolsOpen: false), b =>
            {
                Move(b, DeskBrowser.TopLeft + new Vector(200, 200)); // each window's name is looked up once before
                Move(b, DeskNotes.TopLeft + new Vector(140, 220));
            });
            (view.Width, view.Height) = (Desk.Width, Desk.Height);
            window.Content = view;
            await Task.Delay(300);
            stage.Put(view, default, null);

            using var clip = Film(stage, dir, "lens");
            await clip.Go(DeskNotes.TopLeft + new Vector(140, 220), 0.04, p => Move(board, p));
            await clip.Hold(0.5);
            await clip.Go(new Point(330, 300), 0.6, p => Move(board, p));
            await clip.Hold(0.4);
            var at = Pixels(clip.Pointer!.Value);
            await clip.Grab(() => board.Press(at.X, at.Y));
            await clip.Hold(0.08);
            board.Release(at.X, at.Y);
            check("the window is picked", board.Area == DeskPixels(DeskBrowser));
            await clip.Hold(0.45);

            await clip.Go(DeskBrowser.BottomRight, 0.45);
            at = Pixels(clip.Pointer!.Value);
            await clip.Grab(() => board.Grab(AreaGrip.Right | AreaGrip.Bottom, at.X, at.Y));
            await clip.Go(new Point(574, 366), 0.6, p => Move(board, p));
            at = Pixels(clip.Pointer!.Value);
            board.Release(at.X, at.Y);
            await clip.Hold(0.3);

            var layer = board.Drawing!;
            await Tool(Tr("펜, 색, 굵기를 펼치거나 접습니다", "Show or hide pens, colors, and sizes"), 0.45);
            await clip.Hold(0.2);
            await Tool(Tr("화살표 (A), Shift로 45° 단위", "Arrow (A), Shift for 45° steps"), 0.35);
            await Drag(new Point(502, 182), new Point(En ? 471 : 403, 165), 0.4);
            await Tool(Tr("번호 (N), 누를 때마다 다음 번호", "Number (N), each click adds the next"), 0.45);
            foreach (var spot in new[] { new Point(524, 186), new Point(En ? 470 : 462, 287) })
            {
                await clip.Go(spot, 0.4);
                await clip.Grab(() => layer.AddForQa("number", 0, Inside(spot)));
                await clip.Hold(0.08);
            }
            await Tool(Tr("모자이크 (M), 가릴 곳을 드래그", "Mosaic (M), drag over what to hide"), 0.4);
            await Drag(new Point(272, 202), new Point(562, 265), 0.6);
            await clip.Hold(0.5);

            var area = board.Area!.Value;
            var copy = Seen<TextBlock>(view).First(t => t.Text == Tr("복사", "Copy"));
            await clip.Go(copy, 0.45);
            await clip.Grab(() => { });
            var picked = layer.FinishPick(area, ScreenGrab.Crop(desk, area.X, area.Y, area.Width, area.Height), "capture");
            var picture = BitmapSource.Create(area.Width, area.Height, 96, 96, PixelFormats.Bgra32, null, picked.Bgra, area.Width * 4);
            nw.Add(host.CopiedCard(host.KeepPick(picked), picture, Path.Combine(Paths.Screenshots, "Bloom.png")));
            await Task.Delay(300);
            stage.Take(view);
            var card = (FrameworkElement)nw.Content;
            stage.Put(card, new Point(Desk.Width - card.ActualWidth, Desk.Height - card.ActualHeight), null, 0);
            const int coming = 5;
            for (int i = 1; i <= coming; i++)
            {
                stage.Fade(card, (double)i / coming);
                await clip.Hold(0.04);
            }
            await clip.Hold(1.7);
            await Finish(clip, check);

            Point Inside(Point p) => p - (Vector)DeskBrowser.TopLeft;

            async Task Tool(string tip, double seconds)
            {
                await clip.Go(Seen<BarButton>(view).First(b => Equals(b.ToolTip, tip)), seconds);
                await clip.Press();
            }

            async Task Drag(Point from, Point to, double seconds)
            {
                await clip.Go(from, 0.3);
                await clip.Grab(() => { });
                await clip.Go(to, seconds, p => layer.DragForQa(Inside(from), Inside(p), false));
                layer.DragForQa(Inside(from), Inside(to), true);
                await clip.Hold(0.12);
            }
        }
        finally
        {
            nw.Close();
            window.Close();
            DeskScale = was;
        }

        static (int X, int Y) Pixels(Point p) => ((int)(p.X * DeskScale), (int)(p.Y * DeskScale));

        static void Move(PickBoard board, Point p)
        {
            var (x, y) = Pixels(p);
            board.Move(x, y);
        }
    });
}
