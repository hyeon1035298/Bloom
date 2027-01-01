using System;
using System.Windows;
using System.Windows.Media.Imaging;

namespace Bloom.Ui;

/// Where a picture an AI made stands: `at` has its size from the start, and `show` puts the picture in while it is near
/// what the conversation shows (null: nothing). `room`: the most the place takes, which the picture fits in or `covers`.
internal sealed class MadePlace(FrameworkElement at, MadePicture picture, Size room, bool covers, Action<BitmapSource?> show)
{
    private int wide; // how many pixels wide the picture in it was asked for; 0 = none is in

    public string Path => picture.Path;

    /// The picture in at once when it is still kept from the last time the conversation was drawn.
    public void Start(MadePictures pictures)
    {
        int asked = pictures.WidthFor(picture, room, covers);
        if (pictures.Kept(picture, asked) is { } pixels) Put(pixels, asked);
    }

    /// The picture decoded near what is seen and let go away from it. False when its file does not decode.
    public bool Look(MadePictures pictures)
    {
        if (!pictures.Near(at))
        {
            if (wide > 0) Put(null, 0);
            return true;
        }
        int asked = pictures.WidthFor(picture, room, covers);
        if (wide >= asked) return true;
        if (pictures.Read(picture, asked) is not { } pixels) return false;
        Put(pixels, asked);
        return true;
    }

    private void Put(BitmapSource? pixels, int asked)
    {
        wide = asked;
        show(pixels);
    }
}
