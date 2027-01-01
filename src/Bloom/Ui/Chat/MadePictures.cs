using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace Bloom.Ui;

/// The pictures AIs made as one conversation, scrolled in `view`, shows them: decoded once they are near what is seen, and
/// the last ones used kept up to a limit, so that a conversation drawn again does not decode them again.
internal sealed class MadePictures(ScrollViewer view)
{
    /// The most that is kept, in bytes of pixels.
    internal const long Most = 16 << 20;

    /// How far above or under what is seen a picture is decoded already, so that it is there when it is scrolled to.
    private const double Ahead = 360;

    private readonly List<(MadePicture Picture, int Wide, BitmapSource Pixels)> kept = new(); // the last one used at the end

    public bool Near(FrameworkElement at)
    {
        double top = at.TranslatePoint(new Point(), view).Y;
        return top < view.ViewportHeight + Ahead && top + at.ActualHeight > -Ahead;
    }

    /// How many pixels wide a picture is decoded for a place of this size (MadePicture.WidthFor).
    public int WidthFor(MadePicture picture, Size room, bool covers) =>
        picture.WidthFor(new Size(BigSymbol.Pixels(view, room.Width), BigSymbol.Pixels(view, room.Height)), covers);

    /// The picture when it is still kept at least `wide` pixels wide.
    public BitmapSource? Kept(MadePicture picture, int wide)
    {
        int at = kept.FindLastIndex(k => k.Wide >= wide && k.Picture == picture);
        if (at < 0) return null;
        var found = kept[at];
        kept.RemoveAt(at);
        kept.Add(found);
        return found.Pixels;
    }

    /// The picture, decoded now unless it is still kept; null when its file does not decode.
    public BitmapSource? Read(MadePicture picture, int wide)
    {
        if (Kept(picture, wide) is { } before) return before;
        if (ChatView.TryLoadPicture(picture.Path, wide, fresh: true) is not { } read) return null;
        kept.Add((picture, wide, read));
        long all = kept.Sum(k => Bytes(k.Pixels));
        while (all > Most && kept.Count > 1)
        {
            all -= Bytes(kept[0].Pixels);
            kept.RemoveAt(0);
        }
        return read;
    }

    public void Clear() => kept.Clear();

    private static long Bytes(BitmapSource pixels) => 4L * pixels.PixelWidth * pixels.PixelHeight;
}
