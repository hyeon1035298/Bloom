using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Bloom.Ui;

/// The small square before a row of the left column: a part of a picture filling it.
internal static class StudioCrop
{
    /// `part` (0–1 of the picture's sides) of `picture`; an empty tile without either.
    public static SmoothBorder Of(BitmapSource? picture, Rect? part, double side = StudioRow.Lead)
    {
        var b = new SmoothBorder { Width = side, Height = side, Role = () => StudioRow.LeadCorner, Background = Theme.P.Tile };
        if (picture is null || part is not { IsEmpty: false, Width: > 0, Height: > 0 } p) return b;
        var brush = new ImageBrush(picture) { Viewbox = p, Stretch = Stretch.UniformToFill };
        RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.HighQuality);
        brush.Freeze();
        b.Background = brush;
        return b;
    }
}
