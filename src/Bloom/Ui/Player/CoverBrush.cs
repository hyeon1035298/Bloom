using System.Windows.Media;

namespace Bloom.Ui;

/// Paints a song's cover on its square, which is mostly far smaller than the picture (NowPlaying.ArtPixels).
internal static class CoverBrush
{
    public static ImageBrush Of(ImageSource cover)
    {
        var brush = new ImageBrush(cover) { Stretch = Stretch.UniformToFill };
        RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.HighQuality);
        return brush;
    }
}
