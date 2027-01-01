using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Bloom.Core;

namespace Bloom.Lab;

/// Draws a picture inside a device as WPF vector art into a Pbgra32 bitmap `OutputWidth` wide. Layers, bottom to top:
/// soft shadow, buttons and stand, case, glass, screen fill, the picture (fitted without stretching, clipped to the
/// display outline), cutouts. Landscape turns the hardware and the screen together; the picture stays upright.
/// Call it on a thread with a WPF dispatcher (STA), like any drawing code.
internal static class DeviceFrameRenderer
{
    /// The shadow reaches this fraction of the output's width beyond the device and sits this much lower.
    private const double ShadowReach = 0.035;

    private const double ShadowDrop = 0.012;
    private const int ShadowLayers = 18;
    private const double ShadowStrength = 0.4;
    private const double Dpi = 96;

    public static BitmapSource Render(DeviceSpec d, bool landscape, BitmapSource? content, FrameOptions o)
    {
        var design = FrameDesign.For(d);
        var layout = new FrameLayout(design, d, landscape, o);

        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.Fant);
        using (var dc = visual.RenderOpen())
        {
            if (o.Background is { } bg) dc.DrawRectangle(FramePaint.Solid(bg), null, new Rect(0, 0, layout.Width, layout.Height));
            if (o.Shadow) DrawShadow(dc, design, layout);

            dc.PushTransform(new MatrixTransform(layout.ToOutput));
            design.DrawBody(dc, o);
            dc.DrawGeometry(FramePaint.Solid(o.ScreenFill), null, design.ScreenOutline);
            if (content is not null) DrawContent(dc, design, layout, d, content, o);
            design.DrawCutouts(dc, o);
            dc.Pop();
        }

        var bitmap = new RenderTargetBitmap(layout.Width, layout.Height, Dpi, Dpi, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }

    /// The screen's bounds in the output's pixels: where the picture shows.
    public static Rect ScreenRect(DeviceSpec d, bool landscape, FrameOptions o) => new FrameLayout(FrameDesign.For(d), d, landscape, o).ScreenOut;

    /// The output's size in pixels.
    public static Size OutputSize(DeviceSpec d, bool landscape, FrameOptions o)
    {
        var l = new FrameLayout(FrameDesign.For(d), d, landscape, o);
        return new Size(l.Width, l.Height);
    }

    /// How `content` sits on the screen: the part that shows and how much of the picture is cropped (Cover) or left blank (Contain: nothing cropped).
    public static FrameFit Fit(DeviceSpec d, bool landscape, BitmapSource content, FrameOptions o) => Fit(d, landscape, content.PixelWidth, content.PixelHeight, o);

    /// Fit for a picture this many pixels large.
    public static FrameFit Fit(DeviceSpec d, bool landscape, int width, int height, FrameOptions o)
    {
        var box = new FrameLayout(FrameDesign.For(d), d, landscape, o).ScreenBox(d);
        return FrameFit.Compute(box.Width, box.Height, width, height, o.Fit);
    }

    /// The hardware's outline in output pixels (what is not transparent when the background is, shadow aside).
    public static Geometry Silhouette(DeviceSpec d, bool landscape, FrameOptions o)
    {
        var design = FrameDesign.For(d);
        var g = design.Silhouette.Clone();
        g.Transform = new MatrixTransform(new FrameLayout(design, d, landscape, o).ToOutput);
        g.Freeze();
        return g;
    }

    /// Writes the picture as a PNG (alpha kept), creating the folder.
    public static void SavePng(BitmapSource image, string path)
    {
        string? dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        AtomicFile.Write(path, encoder.Save);
    }

    private static void DrawContent(DrawingContext dc, FrameDesign design, FrameLayout layout, DeviceSpec d, BitmapSource content, FrameOptions o)
    {
        var box = layout.ScreenBox(d);
        var fit = FrameFit.Compute(box.Width, box.Height, content.PixelWidth, content.PixelHeight, o.Fit);
        Rect screen = design.Screen;
        var centre = new Point(screen.Left + screen.Width / 2, screen.Top + screen.Height / 2);
        var dest = new Rect(centre.X - box.Width / 2 + fit.Dest.X, centre.Y - box.Height / 2 + fit.Dest.Y, fit.Dest.Width, fit.Dest.Height);
        dc.PushClip(design.ScreenOutline);
        if (layout.Turned) dc.PushTransform(new RotateTransform(-FrameLayout.LandscapeAngle, centre.X, centre.Y));
        dc.DrawImage(content, dest);
        if (layout.Turned) dc.Pop();
        dc.Pop();
    }

    /// A soft shadow of stacked, widening strokes of the silhouette, each faint: the falloff is their count. Strokes only:
    /// a fill would show as a hard-edged band where the shadow is offset below the device.
    private static void DrawShadow(DrawingContext dc, FrameDesign design, FrameLayout layout)
    {
        double reachPx = ShadowReach * layout.Width;
        var m = layout.ToOutput;
        m.Translate(0, ShadowDrop * layout.Width);
        dc.PushTransform(new MatrixTransform(m));
        byte alpha = (byte)Math.Round(255 * ShadowStrength / ShadowLayers);
        var brush = FramePaint.Solid(Color.FromArgb(alpha, 0, 0, 0));
        for (int i = 1; i <= ShadowLayers; i++)
        {
            double thickness = 2 * reachPx / layout.Scale * i / ShadowLayers;
            var pen = new Pen(brush, thickness) { LineJoin = PenLineJoin.Round };
            pen.Freeze();
            dc.DrawGeometry(null, pen, design.Silhouette);
        }
        dc.Pop();
    }
}
