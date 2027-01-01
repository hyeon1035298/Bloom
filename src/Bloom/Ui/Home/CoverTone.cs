using System;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Bloom.Ui;

/// The colour a cover gives the plate it lies on: its own, quiet enough for words in either theme.
internal sealed class CoverTone
{
    /// A cover is looked at this small.
    private const int Side = 24;

    /// What a pixel counts beside its colourfulness, so that a dull cover has a tone of all of it; and the least of that, on
    /// average, a cover needs to have a colour of its own.
    private const double Every = 6, Coloured = 12;

    /// The plate: how colourful, and how light in either theme.
    private const double DepthLeast = 0.12, DepthMost = 0.22, Dark = 0.22, Light = 0.88;

    private static readonly ConditionalWeakTable<ImageSource, CoverTone> Known = [];

    /// Null: the cover has no colour.
    private readonly (double Hue, double Depth)? tone;

    private CoverTone((double Hue, double Depth)? tone) => this.tone = tone;

    /// Whether `cover` has one. It is looked at once.
    public static CoverTone? Of(ImageSource? cover) => cover is not null && Known.GetValue(cover, static c => new CoverTone(Read(c))) is { tone: not null } has ? has : null;

    /// What it paints a plate with in the theme there is now.
    public Brush Plate()
    {
        var (hue, depth) = tone!.Value;
        var brush = new SolidColorBrush(Hsl.To(byte.MaxValue, hue, depth, Theme.P.Dark ? Dark : Light));
        brush.Freeze();
        return brush;
    }

    private static (double Hue, double Depth)? Read(ImageSource cover)
    {
        if (cover is not BitmapSource { PixelWidth: > 0, PixelHeight: > 0 } picture) return null;
        var small = new FormatConvertedBitmap(new TransformedBitmap(picture, new ScaleTransform(Math.Min(1, (double)Side / picture.PixelWidth), Math.Min(1, (double)Side / picture.PixelHeight))), PixelFormats.Bgra32, null, 0);
        const int bytes = 4;
        int stride = small.PixelWidth * bytes;
        var pixels = new byte[stride * small.PixelHeight];
        small.CopyPixels(pixels, stride, 0);
        double red = 0, green = 0, blue = 0, all = 0, colours = 0, counted = 0;
        for (int i = 0; i < pixels.Length; i += bytes)
        {
            var (b, g, r, seen) = (pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3] / 255.0);
            double colour = Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b)), counts = seen * (Every + colour);
            (red, green, blue, all) = (red + counts * r, green + counts * g, blue + counts * b, all + counts);
            (colours, counted) = (colours + seen * colour, counted + seen);
        }
        if (all == 0 || colours / counted < Coloured) return null;
        var (hue, depth, _) = Hsl.From(Color.FromRgb((byte)(red / all), (byte)(green / all), (byte)(blue / all)));
        return (hue, Math.Clamp(depth, DepthLeast, DepthMost));
    }
}
