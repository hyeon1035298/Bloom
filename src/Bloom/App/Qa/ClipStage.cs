using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using Bloom.Ui;

namespace Bloom.App;

/// The made-up desktop a moving picture is taken of (ClipRecorder): windows of the app, each on its glass as the app's own glass
/// shows it on the screen (OwnGlass): what is behind, blurred, in the frost's colours, under the tint, with the rim and the
/// shadows. The windows leave all that out of their own pictures meanwhile (SheetPaint.GlassUnder).
internal sealed class ClipStage : IDisposable
{
    /// What Windows blurs the screen behind a window by, as WPF's blur has it, and the most that can do. The blur is taken of a
    /// picture `Coarse` times smaller, which shows no difference and is soon done.
    private const double Blurred = 90, MostBlur = 100;
    private const int Coarse = 3;

    private sealed class Sheet(FrameworkElement content, Func<double>? round, bool foot)
    {
        public FrameworkElement Content => content;
        public bool Plain => round is null;
        public double Round => round?.Invoke() ?? 0;
        public Point Corner;
        public double Opacity = 1;

        /// Its shadows and its ground, and what they were drawn for, while it lies on the desktop alone.
        public BitmapSource? Under;
        public (Rect Place, double Round, GlassLook? Look) For;

        private Size Room => content.LayoutTransform.TransformBounds(new Rect(content.RenderSize)).Size;

        public Point At => foot ? new Point(Corner.X, Math.Round(Corner.Y - Room.Height)) : Corner;

        public Rect Place => new(At, Room);
    }

    private readonly BitmapSource wall, softWall;
    private readonly List<Sheet> sheets = [];

    /// In dip, which are the picture's pixels.
    public Size Size { get; }

    /// `back`: the desktop's picture; null: a plain dark one.
    public ClipStage(double width, double height, ImageBrush? back)
    {
        Size = new Size(width, height);
        wall = Drawn(dc => dc.DrawRectangle(back ?? (Brush)new SolidColorBrush(Color.FromRgb(0x1B, 0x1D, 0x27)), null, new Rect(Size)));
        softWall = Soft(wall);
        SheetPaint.GlassUnder = true;
    }

    public void Dispose() => SheetPaint.GlassUnder = false;

    /// `content` is all of a window, whose corners are `round`; null: it lies on no glass. `at`: its upper left corner; `foot`: its
    /// lower left one, which stays where it is as the window grows.
    public void Put(FrameworkElement content, Point at, Func<double>? round, double opacity = 1, bool foot = false) =>
        sheets.Add(new Sheet(content, round, foot) { Corner = at, Opacity = opacity });

    public void Take(FrameworkElement content) => sheets.RemoveAll(s => s.Content == content);

    /// How much of the window is there, 0 to 1, while it comes or goes.
    public void Fade(FrameworkElement content, double opacity) => sheets.Find(s => s.Content == content)!.Opacity = opacity;

    public Point PlaceOf(FrameworkElement content) => sheets.Find(s => s.Content == content)!.At;

    /// To a whole pixel, as a window goes.
    public void Move(FrameworkElement content, Point to) => sheets.Find(s => s.Content == content)!.Corner = new Point(Math.Round(to.X), Math.Round(to.Y));

    /// Where `p` of `el`, something in one of the windows, is on the desktop.
    public Point Of(Visual el, Point p)
    {
        var sheet = sheets.Last(s => s.Content == el || s.Content.IsAncestorOf(el));
        return sheet.At + (Vector)el.TransformToVisual(sheet.Content).Transform(p);
    }

    /// Where the desktop's `p` is in `el`, whichever window is there.
    public Point In(Visual el, Point p)
    {
        var sheet = sheets.Last(s => s.Content == el || s.Content.IsAncestorOf(el));
        return sheet.Content.TransformToVisual(el).Transform(p - (Vector)sheet.At);
    }

    /// What lies at `p`, the window in front first.
    public UIElement? Hit(Point p)
    {
        if (sheets.FindLast(s => s.Place.Contains(p)) is not { } sheet) return null;
        var on = sheet.Content.InputHitTest(p - (Vector)sheet.At) as DependencyObject;
        while (on is not (null or UIElement)) on = LogicalTreeHelper.GetParent(on); // words in a line of text
        return on as UIElement;
    }

    /// The desktop now, with what `over` draws on it. A window's glass shows the windows behind it too.
    public RenderTargetBitmap Draw(Action<DrawingContext> over)
    {
        var all = wall;
        foreach (var s in sheets)
        {
            s.Content.UpdateLayout();
            var place = s.Place;
            var picture = new RenderTargetBitmap((int)Math.Round(place.Width), (int)Math.Round(place.Height), 96, 96, PixelFormats.Pbgra32);
            picture.Render(s.Content);
            bool alone = !sheets.TakeWhile(o => o != s).Any(o => o.Place.IntersectsWith(place));
            var (behind, under) = (all, s.Plain ? null : Under(s, alone ? null : all));
            all = Drawn(dc =>
            {
                dc.DrawImage(behind, new Rect(Size));
                dc.PushOpacity(s.Opacity);
                if (under is not null) dc.DrawImage(under, new Rect(Size));
                dc.PushClip(new RectangleGeometry(place, s.Round, s.Round));
                dc.DrawImage(picture, place);
                dc.Pop();
                dc.Pop();
            });
        }
        return Drawn(dc =>
        {
            dc.DrawImage(all, new Rect(Size));
            over(dc);
        });
    }

    /// `behind`: the desktop with the windows behind this one; null: its picture alone.
    private BitmapSource Under(Sheet sheet, BitmapSource? behind)
    {
        var look = GlassLook.Window(Theme.P.Dark);
        var now = (sheet.Place, sheet.Round, look);
        if (behind is null && sheet.Under is { } kept && sheet.For.Place == now.Place && sheet.For.Round == now.Round && ReferenceEquals(sheet.For.Look, look)) return kept;
        var all = new ContainerVisual();
        foreach (var s in look.Shadows(true))
        {
            var shade = new DrawingVisual { Effect = new BlurEffect { Radius = Math.Min(MostBlur, s.Blur * ShadowReach.BlurPerCss), RenderingBias = RenderingBias.Quality } };
            using (var dc = shade.RenderOpen())
            {
                var at = Rect.Offset(Rect.Inflate(now.Place, s.Spread, s.Spread), 0, s.OffsetY);
                dc.DrawRoundedRectangle(new SolidColorBrush(s.Color) { Opacity = s.Opacity }, null, at, now.Round, now.Round);
            }
            all.Children.Add(shade);
        }
        var ground = new DrawingVisual();
        using (var dc = ground.RenderOpen())
        {
            var glass = behind is null ? Glass(look, now.Place, wall, softWall) : Glass(look, now.Place, behind, Soft(behind));
            dc.DrawRoundedRectangle(new ImageBrush(glass) { Stretch = Stretch.Fill }, null, now.Place, now.Round, now.Round);
            double inside = now.Round - SheetPaint.RimWidth / 2;
            dc.DrawRoundedRectangle(null, new Pen(SheetPaint.Rim(Theme.P.Dark), SheetPaint.RimWidth), Rect.Inflate(now.Place, -SheetPaint.RimWidth / 2, -SheetPaint.RimWidth / 2), inside, inside);
        }
        all.Children.Add(ground);
        var under = Drawn(all);
        (sheet.Under, sheet.For) = (behind is null ? under : null, now);
        return under;
    }

    /// The desktop's picture `sharp`, blurred as Windows blurs it. It goes on past its edges, which would else grow dark.
    private RenderTargetBitmap Soft(BitmapSource sharp)
    {
        var (few, reach) = (new Rect(0, 0, Size.Width / Coarse, Size.Height / Coarse), Blurred / Coarse);
        var soft = new DrawingVisual { Effect = new BlurEffect { Radius = reach, RenderingBias = RenderingBias.Quality } };
        using (var dc = soft.RenderOpen())
            dc.DrawRectangle(new ImageBrush(sharp) { TileMode = TileMode.FlipXY, Viewport = few, ViewportUnits = BrushMappingMode.Absolute }, null, Rect.Inflate(few, reach, reach));
        var small = new RenderTargetBitmap((int)Math.Ceiling(few.Width), (int)Math.Ceiling(few.Height), 96, 96, PixelFormats.Pbgra32);
        small.Render(soft);
        return Drawn(dc => dc.DrawImage(small, new Rect(0, 0, small.PixelWidth * Coarse, small.PixelHeight * Coarse)));
    }

    /// What is seen in the glass at `place`: GlassEffect's colours and light, the screen itself through what the haze leaves
    /// of it, the tint over them.
    private static BitmapSource Glass(GlassLook look, Rect place, BitmapSource all, BitmapSource blurred)
    {
        var part = new Int32Rect((int)place.X, (int)place.Y, (int)Math.Round(place.Width), (int)Math.Round(place.Height));
        int stride = part.Width * 4;
        byte[] soft = new byte[stride * part.Height], sharp = new byte[stride * part.Height];
        blurred.CopyPixels(part, soft, stride, 0);
        all.CopyPixels(part, sharp, stride, 0);
        var (top, bottom) = look.TintEnds;
        var frost = look.Frost;
        double tint = top.A / 255.0;
        for (int y = 0; y < part.Height; y++)
        {
            double down = (double)y / part.Height;
            double[] over = [top.B + (bottom.B - top.B) * down, top.G + (bottom.G - top.G) * down, top.R + (bottom.R - top.R) * down];
            for (int i = y * stride; i < (y + 1) * stride; i += 4)
            {
                double light = (0.0722 * soft[i] + 0.7152 * soft[i + 1] + 0.2126 * soft[i + 2]) / 255;
                for (int c = 0; c < 3; c++)
                {
                    double v = Math.Clamp(light + (soft[i + c] / 255.0 - light) * frost.Saturation, 0, 1);
                    v = 255 * (frost.Black + (frost.White - frost.Black) * Math.Pow(v, frost.Bend));
                    v = sharp[i + c] + (v - sharp[i + c]) * look.Haze;
                    soft[i + c] = (byte)Math.Round(v + (over[c] - v) * tint);
                }
                soft[i + 3] = 255;
            }
        }
        return BitmapSource.Create(part.Width, part.Height, 96, 96, PixelFormats.Pbgra32, null, soft, stride);
    }

    private RenderTargetBitmap Drawn(Action<DrawingContext> draw)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen()) draw(dc);
        return Drawn(visual);
    }

    private RenderTargetBitmap Drawn(Visual visual)
    {
        var picture = new RenderTargetBitmap((int)Size.Width, (int)Size.Height, 96, 96, PixelFormats.Pbgra32);
        picture.Render(visual);
        picture.Freeze();
        return picture;
    }
}
