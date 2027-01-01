using System;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Bloom.Native;
using Bloom.Ocr;

namespace Bloom.App;

/// The made-up desktop the draw set picks areas of, a web page in a browser beside a list of notes, and a pick on it:
/// one monitor's overlay (AreaView) laid out without a window, so nothing covers a real screen.
internal static partial class Captures
{
    private static double DeskScale { get; set; } = 2; // the made-up monitor's scale: its pixels per DIP
    private static readonly Size Desk = new(920, 560);
    private static readonly Rect DeskBrowser = new(34, 30, 552, 452), DeskNotes = new(612, 117, 284, 325);

    private static ScreenRect DeskPixels(Rect r) => new((int)(r.X * DeskScale), (int)(r.Y * DeskScale), (int)(r.Width * DeskScale), (int)(r.Height * DeskScale));

    /// A monitor of `room` DIPs with the desktop on it, after `act` did to the pick what a hand would. `laid`: a capture
    /// drawn on again.
    private static async Task<(AreaView view, PickBoard board)> DeskPick(BitmapSource desk, Size room, DrawPreferences preferences, Action<PickBoard> act, ScreenRect? laid = null)
    {
        var mon = DeskPixels(new Rect(room));
        AreaTarget[] windows = [new(DeskPixels(DeskBrowser), 1), new(DeskPixels(DeskNotes), 2)];
        // the sample's words are the picture's, not the app's: no Tr (its tables would want them in every language)
        var targets = new AreaTargets([mon], windows, w => w == 1 ? (En ? "Browser" : "브라우저") : (En ? "Notes" : "메모"));
        var board = new PickBoard(targets, true, _ => { }, laid);
        var theme = DrawTheme.Capture();
        var work = mon with { Height = mon.Height - (int)(32 * DeskScale) }; // over a taskbar
        var view = new AreaView(desk, mon, default, board, Host.LensHint("capture"), theme,
            (canvas, sel, size, keepOff) => new DrawLayer(canvas, sel, size, _ => { }, preferences, theme, _ => { }, keepOff, laid is not null, desk), work);
        VisualTreeHelper.SetRootDpi(view, new DpiScale(DeskScale, DeskScale));
        LayOut(view, room);
        act(board);
        await Task.Delay(80); // the lit window's name is looked up on another thread
        LayOut(view, room);
        return (view, board);
    }

    private static void LayOut(UIElement view, Size room)
    {
        view.Measure(room);
        view.Arrange(new Rect(room));
        view.UpdateLayout();
    }

    private static RenderTargetBitmap DeskPicture(AreaView view, Size room)
    {
        var picture = new RenderTargetBitmap((int)(room.Width * DeskScale), (int)(room.Height * DeskScale), 96 * DeskScale, 96 * DeskScale, PixelFormats.Pbgra32);
        picture.Render(view);
        return picture;
    }

    /// A drag from one corner of `area` (DIPs) to the other.
    private static void DeskDrag(PickBoard board, Rect area)
    {
        var a = DeskPixels(area);
        board.Press(a.X, a.Y);
        board.Move(a.X + a.Width / 2, a.Y + a.Height / 2);
        board.Release(a.Right, a.Bottom);
    }

    /// The desktop's picture, one of its pixels to one of the made-up monitor's.
    private static BitmapSource DeskDrawing()
    {
        var family = new FontFamily("Segoe UI, Malgun Gothic");
        static SolidColorBrush Ink(uint rgb) => new(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            void Box(uint rgb, double x, double y, double w, double h, double r = 0) => dc.DrawRoundedRectangle(Ink(rgb), null, new Rect(x, y, w, h), r, r);
            void Say(string s, double x, double y, double size, uint rgb, bool bold = false, double wide = 400)
            {
                var face = new Typeface(family, FontStyles.Normal, bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal);
                dc.DrawText(new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, size, Ink(rgb), DeskScale) { MaxTextWidth = wide, LineHeight = size * 1.62 }, new Point(x, y));
            }
            dc.PushTransform(new ScaleTransform(DeskScale, DeskScale));
            dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(0x33, 0x40, 0x4E), Color.FromRgb(0x4A, 0x55, 0x66), 0), null, new Rect(Desk));

            Box(0xDDE0E5, DeskBrowser.X, DeskBrowser.Y, DeskBrowser.Width, DeskBrowser.Height, 8);
            Box(0xF0F1F3, 44, 37, 190, 40, 6);
            Box(0xF0F1F3, 34, 64, 552, 36);
            Say(En ? "Winter show, Warmth of Light" : "겨울 기획전, 빛의 온도", 58, 40, 12, 0x3A3A42);
            Box(0xE1E3E8, 74, 70, 498, 24, 12);
            Say("museum.example/winter", 87, 73, 11.5, 0x4A4A54);
            Box(0xF6F6F7, 34, 100, 552, 382, 8);
            Box(0xF6F6F7, 34, 100, 552, 20);
            DeskPoster(dc, new Rect(70, 130, 184, 216));
            Say(En ? "Warmth of Light" : "빛의 온도", 84, 140, 15, 0xF3E6DA, true);
            Say("WINTER EXHIBITION", 84, 164, 8.5, 0xD9C8C6);
            Say(En ? "Winter show" : "겨울 기획전", 278, 134, 12, 0x7C7C86);
            Say(En ? "Warmth of Light" : "빛의 온도", 278, 153, 25, 0x25252B, true);
            Say(En ? "Twelve lights from the season of short days. Turn on the small lamp by a work and it takes the color of that day." : "해가 짧은 계절에 만난 빛 열두 점을 모았습니다. 작품 옆의 작은 등을 켜면 그날의 색으로\n바뀝니다.", 278, 200, 13, 0x45454E, false, 282);
            Say(En ? "December 5 to February 28" : "12월 5일부터 2월 28일까지", 278, 275, 13, 0x45454E);
            Say(En ? "Closed on Mondays" : "월요일은 쉽니다", 278, 297, 13, 0x45454E);
            Box(0xE1E2E5, 70, 380, 396, 9, 4.5);
            Box(0xE1E2E5, 70, 401, 480, 9, 4.5);
            Box(0xE1E2E5, 70, 422, 306, 9, 4.5);

            Box(0x3A3B41, DeskNotes.X, DeskNotes.Y, DeskNotes.Width, DeskNotes.Height, 8);
            Say(En ? "Notes" : "메모", 628, 124, 13, 0xC9C9CF);
            var notes = En
                ? new[] { ("See the exhibition", "Saturday afternoon, two tickets"), ("Pick the poster colors", "From orange to navy"), ("Ask about the catalog", "Closed on Mondays"), ("Choose the photos", "Five around sunset") }
                : new[] { ("전시 보러 가기", "토요일 오후, 표는 두 장"), ("포스터 색 정하기", "주황에서 남색으로"), ("도록 문의", "월요일은 쉬는 날"), ("사진 고르기", "해 질 무렵 다섯 장") };
            for (int i = 0; i < notes.Length; i++)
            {
                double y = 153 + i * 55;
                Box(0x4A4B52, DeskNotes.X, y, DeskNotes.Width, 1);
                Say(notes[i].Item1, 628, y + 7, 13, 0xE4E4E8);
                Say(notes[i].Item2, 628, y + 27, 12, 0xA2A2AB);
            }
        }
        var picture = new RenderTargetBitmap((int)(Desk.Width * DeskScale), (int)(Desk.Height * DeskScale), 96, 96, PixelFormats.Pbgra32);
        picture.Render(visual);
        picture.Freeze();
        return picture;
    }

    /// The page's poster: a low sun behind two hills.
    private static void DeskPoster(DrawingContext dc, Rect at)
    {
        dc.PushClip(new RectangleGeometry(at, 3, 3));
        dc.PushTransform(new TranslateTransform(at.X, at.Y));
        var sky = new LinearGradientBrush(Color.FromRgb(0x2B, 0x2F, 0x4A), Color.FromRgb(0xE5, 0x8A, 0x6D), 90);
        sky.GradientStops.Add(new GradientStop(Color.FromRgb(0x7A, 0x45, 0x60), 0.62));
        dc.DrawRectangle(sky, null, new Rect(at.Size));
        dc.DrawEllipse(new LinearGradientBrush(Color.FromRgb(0xF7, 0xD9, 0xA6), Color.FromRgb(0xEE, 0x8F, 0x6C), 90), null, new Point(108, 112), 47, 47);
        dc.DrawGeometry(new SolidColorBrush(Color.FromRgb(0x26, 0x26, 0x3C)), null, Geometry.Parse("M0,150 C34,134 62,140 94,154 S158,170 184,156 V216 H0 Z"));
        dc.DrawGeometry(new SolidColorBrush(Color.FromRgb(0x1A, 0x1B, 0x2C)), null, Geometry.Parse("M0,176 C40,166 74,170 104,180 S160,188 184,178 V216 H0 Z"));
        dc.Pop();
        dc.Pop();
    }
}
