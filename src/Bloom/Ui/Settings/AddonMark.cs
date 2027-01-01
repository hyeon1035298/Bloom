using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Bloom.Addons;

namespace Bloom.Ui;

/// Vector marks share a 30 DIP square at every display scale. State is carried by
/// the switch and words alongside, never by changing the identity of the app.
internal static class AddonMark
{
    public static FrameworkElement For(string id, char glyph, double size)
    {
        if (Theme.P.ContrastTheme || Draw(id) is not { } drawing)
            return new Viewbox { Width = size, Height = size, Child = AddonPictures.Seat(id, glyph, true) };
        var image = new Image { Source = drawing, Stretch = Stretch.Uniform };
        return new SmoothBorder
        {
            Width = size,
            Height = size,
            VerticalAlignment = VerticalAlignment.Center,
            Child = image,
            CornerRadius = new CornerRadius(size * 8 / 30),
            Background = Theme.P.Tile,
            OuterLine = Theme.P.CardLine,
        };
    }

    private static DrawingImage? Draw(string id)
    {
        // Only the built-ins have an image. Do not cache names from a user's local add-ons.
        var group = new DrawingGroup();
        using (var d = group.Open())
        {
            static SolidColorBrush Ink(uint c, byte alpha = 255) =>
                new(Color.FromArgb(alpha, (byte)(c >> 16), (byte)(c >> 8), (byte)c));
            static Pen Stroke(Brush color, double width) => new(color, width)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
                LineJoin = PenLineJoin.Round,
            };
            void Box(double x, double y, double w, double h, double r, Brush ink, Pen? pen = null) =>
                d.DrawRoundedRectangle(ink, pen, new Rect(x, y, w, h), r, r);
            void Dot(double x, double y, double r, Brush ink) => d.DrawEllipse(ink, null, new Point(x, y), r, r);
            void Shape(string path, Brush ink, double width = 0) =>
                d.DrawGeometry(width == 0 ? ink : null, width == 0 ? null : Stroke(ink, width), Geometry.Parse(path));

            Box(0, 0, 30, 30, 8, Brushes.Transparent);
            var white = Brushes.White;
            switch (id)
            {
                case AddonProtocol.Id:
                    var night = Ink(0x242538);
                    Box(0, 0, 30, 30, 8, night);
                    Box(4, 11, 22, 8, 4, white);
                    Dot(8.25, 15, 1.65, Ink(0x6163E9));
                    Dot(12.75, 15, 1.65, Ink(0xEC7296));
                    Box(19, 14, 4.6, 2, 1, night);
                    break;
                case "alt-tab-per-monitor":
                    Box(0, 0, 30, 30, 8, new LinearGradientBrush(Ink(0x547FFF).Color, Ink(0x4755D7).Color, new Point(), new Point(.45, 1)));
                    Box(5, 7, 14, 11, 2.6, Ink(0xFFFFFF, 128), Stroke(white, .65));
                    Box(11, 12, 14, 11, 2.6, white, Stroke(Ink(0x6277EE), .85));
                    Box(13, 14.5, 4.5, 1.55, .7, Ink(0x637DEF));
                    break;
                case "memory-clean":
                    Shape("M5,10 L15,5 25,10 15,15 Z", Ink(0x42D8A3));
                    Shape("M5,13 L15,18 25,13 V17 L15,22 5,17 Z", Ink(0x20A37A));
                    Shape("M5,18 L15,23 25,18 V20.5 L15,25.5 5,20.5 Z", Ink(0x0B7958));
                    break;
                case "brightness":
                    Dot(15, 15, 5.8, Ink(0xFFB320));
                    var beam = Stroke(Ink(0xF29316), 1.92);
                    for (int i = 0; i < 8; i++)
                    {
                        double t = i * Math.PI / 4;
                        Point Ray(double r) => new(15 + Math.Cos(t) * r, 15 + Math.Sin(t) * r);
                        d.DrawLine(beam, Ray(8.6), Ray(10.5));
                    }
                    break;
                case "keep-awake":
                    var cup = Ink(0xEC6348);
                    Shape("M6,12 H21 V16 C21,20.5 18,23 13.5,23 C9,23 6,20.5 6,16 Z", cup);
                    Shape("M20,13 H22 C26,13 26,19 21,19 H20", cup, 1.8);
                    Shape("M10.7,9.6 C8.5,7.6 13,6.5 10.7,4.5 M16,9.6 C13.8,7.6 18,6.5 16,4.5", Ink(0xFF9730), 1.5);
                    Box(6, 24, 17, 1.7, .85, cup);
                    break;
                case "run-card":
                    var violet = Ink(0x6358DD);
                    Box(0, 0, 30, 30, 8, violet);
                    Box(8, 6, 15, 15, 3, Ink(0xFFFFFF, 138));
                    Box(6, 9, 15, 15, 3, white);
                    Shape("M9.2,16.6 L12,19.4 18,13.3", violet, 1.65);
                    break;
                default:
                    return null;
            }
        }
        var image = new DrawingImage(group);
        image.Freeze();
        return image;
    }
}
