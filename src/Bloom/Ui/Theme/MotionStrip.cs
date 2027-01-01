using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Bloom.Ui;

/// The scroll content and its travelling picture share one transform, clip and WPF render batch.
/// Two independently presented windows cannot exchange translucent rows without a gap or overlap.
internal sealed class MotionStrip : Border
{
    private readonly ImageDrawing picture = new();

    public ImageSource? Picture => picture.ImageSource;

    protected override void OnRender(DrawingContext drawing)
    {
        base.OnRender(drawing);
        drawing.DrawDrawing(picture);
    }

    public void Show(BitmapSource image, Rect at)
    {
        picture.Rect = at;
        picture.ImageSource = image;
        Child.Opacity = 0; // The live list still lays out and takes input.
    }

    public void Restore()
    {
        picture.ImageSource = null;
        Child.ClearValue(OpacityProperty);
    }
}
