using System;
using System.Windows;

namespace Bloom.Lab;

/// Where a picture lands on a screen box (the screen as the viewer sees it, upright): `Dest` is the picture's rectangle
/// in box coordinates (it overflows the box for Cover, the overflow is clipped), `Source` the part of the picture that
/// shows, in its pixels, and `Cropped` the fraction of the picture's area that is cut off (0 = nothing lost).
internal sealed record FrameFit(Rect Dest, Rect Source, double Cropped)
{
    public static FrameFit Compute(double boxWidth, double boxHeight, int pictureWidth, int pictureHeight, FrameFitMode mode)
    {
        double sx = boxWidth / pictureWidth, sy = boxHeight / pictureHeight;
        double s = mode == FrameFitMode.Cover ? Math.Max(sx, sy) : Math.Min(sx, sy);
        double w = pictureWidth * s, h = pictureHeight * s;
        var dest = new Rect((boxWidth - w) / 2, (boxHeight - h) / 2, w, h);
        double shownW = Math.Min(w, boxWidth) / s, shownH = Math.Min(h, boxHeight) / s;
        var source = new Rect((pictureWidth - shownW) / 2, (pictureHeight - shownH) / 2, shownW, shownH);
        return new FrameFit(dest, source, 1 - shownW * shownH / ((double)pictureWidth * pictureHeight));
    }
}
