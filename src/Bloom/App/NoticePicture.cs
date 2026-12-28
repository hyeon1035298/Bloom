using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Bloom.App;

/// The picture on a capture's card: a small copy of it (`Thumb`, all a card holds of a capture that may be a whole
/// screen), the file that is handed on when it is dragged into another app, and Bloom's own copy of that file, which is
/// read for it.
internal sealed record NoticePicture(BitmapSource Thumb, string File, string Copy)
{
    /// The picture's place on the card (dip).
    public const double Width = 112, Height = 63;

    /// The copy is this many times the place: sharp on a large screen and on the largest cards.
    private const int Detail = 3;

    public static NoticePicture Of(BitmapSource picture, string file, string copy)
    {
        var cut = Cut(picture.PixelWidth, picture.PixelHeight);
        double scale = Math.Min(1, Width * Detail / cut.Width);
        var small = new TransformedBitmap(new CroppedBitmap(picture, cut), new ScaleTransform(scale, scale));
        var thumb = new FormatConvertedBitmap(small, PixelFormats.Pbgra32, null, 0);
        int stride = thumb.PixelWidth * 4;
        var pixels = new byte[stride * thumb.PixelHeight];
        thumb.CopyPixels(pixels, stride, 0);
        // pixels of its own: the ones above are views that would keep the whole picture
        var own = BitmapSource.Create(thumb.PixelWidth, thumb.PixelHeight, 96, 96, PixelFormats.Pbgra32, null, pixels, stride);
        own.Freeze();
        return new NoticePicture(own, file, copy);
    }

    /// The part of a `w` × `h` picture that fills the place: its top left, as wide or as high as it goes.
    internal static Int32Rect Cut(int w, int h) => w * Height > h * Width
        ? new Int32Rect(0, 0, Math.Clamp((int)Math.Round(h * Width / Height), 1, w), h)
        : new Int32Rect(0, 0, w, Math.Clamp((int)Math.Round(w * Height / Width), 1, h));
}
