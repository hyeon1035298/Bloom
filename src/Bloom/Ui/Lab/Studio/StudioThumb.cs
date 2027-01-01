using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Bloom.Lab;

namespace Bloom.Ui;

/// A session's picture filling its box with round corners (cut to it; a tall one shows its top); its kind's glyph while
/// it has none.
internal sealed class StudioThumb : SmoothBorder
{
    /// Taller than this for its width, a picture shows its top rather than its middle.
    private const double Tall = 1.6;

    private string? shown;

    /// `corner`: its radius in the style shown.
    public StudioThumb(double height, Func<CornerRadius> corner)
    {
        Height = height;
        Role = corner;
        Background = Theme.P.Tile;
        SnapsToDevicePixels = true;
    }

    /// Shows `s`'s picture, read about `width` device pixels wide.
    public void Show(LabSession s, StudioThumbs thumbs, int width)
    {
        string? file = LabCover.Of(s);
        if (file is null)
        {
            shown = null;
            Background = Theme.P.Tile;
            Child = Theme.Glyph(LabKindText.Glyph(s.Kind), 17, Theme.P.TextFaint);
            return;
        }
        shown = file;
        thumbs.Get(file, width, picture =>
        {
            if (shown == file) Fill(picture);
        });
    }

    private void Fill(BitmapSource picture)
    {
        Child = null;
        Background = Cut(picture);
    }

    /// The picture as a brush that fills what it is put on, cut at its sides or its foot.
    public static Brush Cut(BitmapSource picture)
    {
        var brush = new ImageBrush(picture) { Stretch = Stretch.UniformToFill, AlignmentY = picture.PixelHeight > picture.PixelWidth * Tall ? AlignmentY.Top : AlignmentY.Center };
        RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.HighQuality);
        brush.Freeze();
        return brush;
    }
}
