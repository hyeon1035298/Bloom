using System;
using System.Windows;
using System.Windows.Media;

namespace Bloom.Lab;

/// Brushes and pens the frame designs share: restrained metal shading, hairline contours, no texture.
internal static class FramePaint
{
    /// Where the metal's mid tone sits between the lit and the dark corner.
    private const double MetalMid = 0.45;

    /// The glass a bezel is made of, and the black of cutouts.
    public static readonly Color Glass = Color.FromRgb(0x08, 0x08, 0x0A);
    public static readonly Color Cutout = Color.FromRgb(0x03, 0x03, 0x05);

    public static Brush Solid(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    public static Color WithAlpha(Color c, double alpha) => Color.FromArgb((byte)Math.Round(255 * Math.Clamp(alpha, 0, 1)), c.R, c.G, c.B);

    public static Color Lerp(Color a, Color b, double t) => Color.FromRgb(
        (byte)Math.Round(a.R + (b.R - a.R) * t), (byte)Math.Round(a.G + (b.G - a.G) * t), (byte)Math.Round(a.B + (b.B - a.B) * t));

    /// Metal shaded from the lit top-left of `r` to its dark bottom-right.
    public static Brush Metal(DeviceFinish f, Rect r) => Gradient(r.TopLeft, r.BottomRight, (0, f.Light), (MetalMid, Lerp(f.Light, f.Dark, 0.55)), (1, f.Dark));

    /// Metal shaded across `r` from left to right (a stand's neck): the middle catches the light.
    public static Brush MetalAcross(DeviceFinish f, Rect r) =>
        Gradient(r.TopLeft, r.TopRight, (0, f.Dark), (0.3, Lerp(f.Light, f.Dark, 0.15)), (0.55, f.Light), (1, Lerp(f.Light, f.Dark, 0.8)));

    /// Metal shaded from top to bottom of `r`.
    public static Brush MetalDown(DeviceFinish f, Rect r) => Gradient(r.TopLeft, r.BottomLeft, (0, f.Light), (1, Lerp(f.Light, f.Dark, 0.7)));

    public static Brush Gradient(Point from, Point to, params (double Offset, Color Color)[] stops)
    {
        var collection = new GradientStopCollection();
        foreach (var (offset, color) in stops) collection.Add(new GradientStop(color, offset));
        var brush = new LinearGradientBrush(collection, from, to) { MappingMode = BrushMappingMode.Absolute };
        brush.Freeze();
        return brush;
    }

    /// A light line along a case's lit edges that fades out (the polished rim of the metal).
    public static Pen Rim(double thickness)
    {
        var brush = new LinearGradientBrush(
            [new GradientStop(Color.FromArgb(150, 255, 255, 255), 0), new GradientStop(Color.FromArgb(20, 255, 255, 255), 0.5), new GradientStop(Color.FromArgb(70, 255, 255, 255), 1)],
            new Point(0, 0), new Point(1, 1));
        brush.Freeze();
        var pen = new Pen(brush, thickness) { LineJoin = PenLineJoin.Round };
        pen.Freeze();
        return pen;
    }

    /// A hairline that keeps a light case readable on a light background.
    public static Pen Contour(double thickness, double alpha = 0.3)
    {
        var pen = new Pen(Solid(Color.FromArgb((byte)Math.Round(255 * alpha), 0, 0, 0)), thickness) { LineJoin = PenLineJoin.Round };
        pen.Freeze();
        return pen;
    }

    public static Pen Line(Color c, double thickness)
    {
        var pen = new Pen(Solid(c), thickness) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        pen.Freeze();
        return pen;
    }
}
