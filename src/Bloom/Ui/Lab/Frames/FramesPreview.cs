using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Bloom.Ui;

/// The framed picture as it will be saved, fitted into a card: a checkerboard behind it so a transparent background reads
/// as one, and the output's pixel size in the corner.
internal sealed class FramesPreview : SmoothBorder
{
    private const double Inset = 20, Tile = 24, SizeSpace = 14;

    private readonly Grid stage = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly Image image = new() { Stretch = Stretch.None };
    private readonly TextBlock size = Theme.T("", 11.5, Theme.P.TextFaint, Theme.Regular, false);

    public FramesPreview()
    {
        Role = () => Radii.Card(12);
        Look = c => c.Background = Theme.P.Card;
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.Fant);
        stage.Children.Add(image);
        var box = new Viewbox { Stretch = Stretch.Uniform, Margin = new Thickness(Inset), Child = stage };
        size.FontFamily = Theme.Mono;
        size.HorizontalAlignment = HorizontalAlignment.Right;
        size.VerticalAlignment = VerticalAlignment.Bottom;
        size.Margin = new Thickness(0, 0, SizeSpace, SizeSpace);
        var layers = new Grid();
        layers.Children.Add(box);
        layers.Children.Add(size);
        Child = layers;
    }

    /// Shows `picture` over the checkerboard, `outputSize` ("1600 × 2000") in the corner.
    public void Show(BitmapSource? picture, string outputSize)
    {
        image.Source = picture;
        stage.Background = picture is null ? null : Checker();
        size.Text = outputSize;
    }

    /// Two greys in squares, light or dark by the theme; tiles are in the picture's own pixels, so they scale with it.
    private static Brush Checker()
    {
        bool dark = Theme.P.Dark;
        var a = new SolidColorBrush(dark ? Color.FromRgb(0x2B, 0x2C, 0x33) : Color.FromRgb(0xF2, 0xF2, 0xF5));
        var b = new SolidColorBrush(dark ? Color.FromRgb(0x22, 0x23, 0x29) : Color.FromRgb(0xDF, 0xE0, 0xE6));
        var tile = new DrawingGroup();
        tile.Children.Add(new GeometryDrawing(a, null, new RectangleGeometry(new Rect(0, 0, Tile * 2, Tile * 2))));
        tile.Children.Add(new GeometryDrawing(b, null, new RectangleGeometry(new Rect(0, 0, Tile, Tile))));
        tile.Children.Add(new GeometryDrawing(b, null, new RectangleGeometry(new Rect(Tile, Tile, Tile, Tile))));
        var brush = new DrawingBrush(tile)
        {
            TileMode = TileMode.Tile,
            Viewport = new Rect(0, 0, Tile * 2, Tile * 2),
            ViewportUnits = BrushMappingMode.Absolute,
            Viewbox = new Rect(0, 0, Tile * 2, Tile * 2),
            ViewboxUnits = BrushMappingMode.Absolute,
        };
        brush.Freeze();
        return brush;
    }
}
