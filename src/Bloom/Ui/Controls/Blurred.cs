using System;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Bloom.Ui;

/// A blurred picture of what an element shows, worked out once. A BlurEffect on the element (or on a picture of it) is
/// worked out again on the CPU for every frame in which anything over it moves; this one is only drawn.
internal static class Blurred
{
    /// The picture is taken this much smaller: the blur leaves nothing finer, and the work is a quarter.
    private const double Scale = 0.5;

    /// `element` as it is laid out now, blurred by a Gaussian of deviation `sigma` (dip); null while it has no size.
    /// The element has to sit at its parent's corner: a RenderTargetBitmap draws it at its place there, and as clear as
    /// its Opacity makes it.
    public static BitmapSource? Of(FrameworkElement element, double sigma)
    {
        int w = (int)Math.Ceiling(element.ActualWidth * Scale), h = (int)Math.Ceiling(element.ActualHeight * Scale);
        if (w <= 0 || h <= 0) return null;
        var target = new RenderTargetBitmap(w, h, 96 * Scale, 96 * Scale, PixelFormats.Pbgra32);
        target.Render(element);
        var from = new byte[w * h * 4];
        target.CopyPixels(from, w * 4, 0);
        Soften(from, w, h, sigma * Scale);
        var picture = BitmapSource.Create(w, h, 96 * Scale, 96 * Scale, PixelFormats.Pbgra32, null, from, w * 4);
        picture.Freeze();
        return picture;
    }

    /// `pixels`, `w` × `h` of four premultiplied bytes each, blurred in place by a Gaussian of deviation `sigma` pixels, as if
    /// there were nothing past their edges.
    internal static void Soften(byte[] pixels, int w, int h, double sigma)
    {
        var from = MemoryMarshal.Cast<byte, uint>(pixels.AsSpan());
        Span<uint> to = new uint[from.Length];
        int reach = Reach(sigma);
        // three box blurs one after another come close to a Gaussian's curve
        for (int pass = 0; pass < 3; pass++)
        {
            Box(from, to, w, h, 1, w, reach);
            Box(to, from, h, w, w, 1, reach);
        }
    }

    /// How far to each side a box reaches so that three of them spread as a Gaussian of `sigma` pixels does.
    internal static int Reach(double sigma) => (int)Math.Round((Math.Sqrt(4 * sigma * sigma + 1) - 1) / 2);

    /// Each pixel the mean of those up to `reach` before and after it along its line, clear ones past the ends. The
    /// lines are `count` pixels long and `step` pixels apart along, `lines` of them `next` pixels apart.
    private static void Box(ReadOnlySpan<uint> from, Span<uint> to, int count, int lines, int step, int next, int reach)
    {
        // a sum times this, less its last 24 bits, is the sum divided by the box's width, to the last digit while the box
        // is under 256 pixels wide
        uint share = (1u << 24) / (uint)(2 * reach + 1) + 1;
        for (int line = 0; line < lines; line++)
        {
            int at = line * next;
            var sum = Vector128<uint>.Zero; // the four channels at once
            for (int i = 0; i < Math.Min(reach, count); i++) sum += Channels(from[at + i * step]);
            for (int i = 0; i < count; i++)
            {
                if (i + reach < count) sum += Channels(from[at + (i + reach) * step]);
                var mean = (sum * share) >>> 24;
                to[at + i * step] = Vector128.Narrow(Vector128.Narrow(mean, mean), Vector128<ushort>.Zero).AsUInt32().ToScalar();
                if (i - reach >= 0) sum -= Channels(from[at + (i - reach) * step]);
            }
        }
    }

    private static Vector128<uint> Channels(uint pixel) => Vector128.WidenLower(Vector128.WidenLower(Vector128.CreateScalar(pixel).AsByte()));
}
