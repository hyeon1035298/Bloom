using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Bloom.Ui;

/// The mini player's window under everything on it: the song's cover, blurred until only its colours are left, under a dark
/// glass that is as thick as the words need. Worked out once per cover, as a picture so small that drawing it costs nothing.
/// Another cover comes in over the one before.
internal sealed class PlayerGround : FrameworkElement, IStyled
{
    /// The side of the picture the cover is blurred in, and of its middle that the window shows: the blur takes what lies
    /// past the cover's edges for nothing there.
    private const int Side = 64, Seen = 44;

    /// The blur, as a part of the side; how much more colourful it leaves the cover; the glass's colour, and how much of it
    /// lies over the top and the foot.
    private const double Blur = 0.085, Colour = 1.7, GlassTop = 0.50, GlassFoot = 0.66;
    private static readonly Color Glass = Color.FromRgb(0x11, 0x12, 0x1A), Bare = Color.FromRgb(0x4A, 0x4C, 0x54);

    /// As light as the ground may be: the quieter words on a plate over it (Palette.OverCover) then still read at 4.5 to 1.
    internal const double Lightest = 0.058;

    private const double FadeMs = 260;

    private static ImageBrush? bare;

    private readonly Palette look;
    private readonly MotionTrack coming = new();
    private ImageSource? cover;
    private ImageBrush now;
    private ImageBrush? before;
    private double come = 1;

    public PlayerGround(Palette look)
    {
        this.look = look;
        now = bare ??= Bake(null);
        IsHitTestVisible = false;
    }

    public void Show(ImageSource? of)
    {
        if (ReferenceEquals(of, cover)) return;
        cover = of;
        (before, now) = (now, of is null ? bare! : Bake(of));
        coming.Play(this, FadeMs, t =>
        {
            come = t;
            InvalidateVisual();
        }, () => before = null, fade: true);
    }

    public void Restyle() => InvalidateVisual();

    protected override void OnRender(DrawingContext drawingContext)
    {
        // a maximized window is cut square
        var corner = new CornerRadius(Window.GetWindow(this)?.WindowState == WindowState.Maximized ? 0 : Radii.Small);
        var shape = SmoothBorder.Shape(new Rect(RenderSize), corner);
        if (look.ContrastTheme) drawingContext.DrawGeometry(look.Solid, null, shape);
        else
        {
            if (before is not null) drawingContext.DrawGeometry(before, null, shape);
            if (before is not null) drawingContext.PushOpacity(come);
            drawingContext.DrawGeometry(now, null, shape);
            if (before is not null) drawingContext.Pop();
        }
        if (ActualWidth > 2 && ActualHeight > 2) drawingContext.DrawGeometry(null, new Pen(look.CardLine, 1), SmoothBorder.Stroke(RenderSize, corner, 1));
    }

    private static ImageBrush Bake(ImageSource? cover)
    {
        // stretched to the window: with nothing but colours left in it no one sees that it is
        var brush = new ImageBrush(Picture(cover)) { Stretch = Stretch.Fill };
        RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.Linear);
        brush.Freeze();
        return brush;
    }

    internal static BitmapSource Picture(ImageSource? cover)
    {
        var wide = Colours(cover);
        Blurred.Soften(wide, Side, Side, Blur * Side);
        const int bytes = 4, edge = (Side - Seen) / 2;
        var seen = new byte[Seen * Seen * bytes];
        for (int y = 0; y < Seen; y++)
        {
            double glass = GlassTop + (GlassFoot - GlassTop) * y / (Seen - 1);
            for (int x = 0; x < Seen; x++)
            {
                int from = ((y + edge) * Side + x + edge) * bytes, to = (y * Seen + x) * bytes;
                // what the blur let run out over the edge is counted back in
                double there = Math.Max(1, (int)wide[from + 3]) / 255.0;
                var c = Color.FromRgb(Of(wide[from + 2], Glass.R), Of(wide[from + 1], Glass.G), Of(wide[from], Glass.B));
                byte Of(byte channel, byte under) => (byte)Math.Round(Math.Min(255, channel / there) * (1 - glass) + under * glass);
                c = Held(c);
                (seen[to], seen[to + 1], seen[to + 2], seen[to + 3]) = (c.B, c.G, c.R, 0xFF);
            }
        }
        var picture = BitmapSource.Create(Seen, Seen, 96, 96, PixelFormats.Bgra32, null, seen, Seen * bytes);
        picture.Freeze();
        return picture;
    }

    /// `c`, under as much more of the glass as makes it no lighter than words can be read on.
    private static Color Held(Color c)
    {
        if (Accents.Luminance(c) <= Lightest) return c;
        double least = 0, most = 1;
        for (int i = 0; i < 8; i++)
        {
            double middle = (least + most) / 2;
            if (Accents.Luminance(Mixed(c, middle)) <= Lightest) most = middle;
            else least = middle;
        }
        return Mixed(c, most);
    }

    private static Color Mixed(Color c, double glass)
    {
        byte Of(byte channel, byte under) => (byte)(channel * (1 - glass) + under * glass);
        return Color.FromRgb(Of(c.R, Glass.R), Of(c.G, Glass.G), Of(c.B, Glass.B));
    }

    /// The cover's pixels, more colourful than they are; with none, a quiet gray-blue.
    private static byte[] Colours(ImageSource? cover)
    {
        const int bytes = 4;
        var pixels = new byte[Side * Side * bytes];
        if (cover is BitmapSource { PixelWidth: > 0, PixelHeight: > 0 } picture)
        {
            var small = new FormatConvertedBitmap(new TransformedBitmap(picture, new ScaleTransform((double)Side / picture.PixelWidth, (double)Side / picture.PixelHeight)), PixelFormats.Bgra32, null, 0);
            small.CopyPixels(new Int32Rect(0, 0, Math.Min(Side, small.PixelWidth), Math.Min(Side, small.PixelHeight)), pixels, Side * bytes, 0);
        }
        for (int i = 0; i < pixels.Length; i += bytes)
        {
            // where the cover is seen through, and where there is none, the quiet colour is
            double there = pixels[i + 3] / 255.0;
            double r = pixels[i + 2] * there + Bare.R * (1 - there), g = pixels[i + 1] * there + Bare.G * (1 - there), b = pixels[i] * there + Bare.B * (1 - there);
            double gray = 0.2126 * r + 0.7152 * g + 0.0722 * b;
            byte More(double channel) => (byte)Math.Clamp(gray + (channel - gray) * Colour, 0, 255);
            (pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]) = (More(b), More(g), More(r), 0xFF);
        }
        return pixels;
    }
}
