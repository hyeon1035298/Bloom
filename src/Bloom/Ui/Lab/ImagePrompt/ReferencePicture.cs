using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Bloom.Core;

namespace Bloom.Ui;

/// A picture drawn as large as the room allows with its own proportions, its corners rounded and, on request, the 10 %
/// grid over it: the reference of 그림에서 프롬프트's result.
internal sealed class ReferencePicture : FrameworkElement
{
    private const double Corner = 10;
    private const int Divisions = 10;

    /// Decoded no wider than this: a screen shows no more, and a big picture stays small in memory.
    private const int DecodeWidthMax = 1800;

    private static readonly Pen GridPen = MakeGridPen();
    private readonly BitmapSource? picture;
    private bool grid;

    public ReferencePicture(string file)
    {
        picture = Load(file);
        SnapsToDevicePixels = true;
    }

    /// The picture's width over its height (1 when it is not there).
    public double Aspect => picture is { PixelHeight: > 0 } p ? (double)p.PixelWidth / p.PixelHeight : 1;

    public bool Grid
    {
        get => grid;
        set
        {
            grid = value;
            InvalidateVisual();
        }
    }

    protected override Size MeasureOverride(Size available)
    {
        double w = double.IsInfinity(available.Width) ? 600 : available.Width, h = double.IsInfinity(available.Height) ? w / Aspect : available.Height;
        double width = Math.Min(w, h * Aspect);
        return new Size(width, width / Aspect);
    }

    protected override void OnRender(DrawingContext dc)
    {
        var box = new Rect(0, 0, ActualWidth, ActualHeight);
        if (box.Width < 1 || box.Height < 1) return;
        var shape = SmoothBorder.Shape(box, new CornerRadius(Corner), 0);
        dc.PushClip(shape);
        if (picture is not null) dc.DrawImage(picture, box);
        else dc.DrawRectangle(Theme.P.Card, null, box);
        if (grid)
            for (int i = 1; i < Divisions; i++)
            {
                double x = Math.Round(box.Width * i / Divisions) + 0.5, y = Math.Round(box.Height * i / Divisions) + 0.5;
                dc.DrawLine(GridPen, new Point(x, 0), new Point(x, box.Height));
                dc.DrawLine(GridPen, new Point(0, y), new Point(box.Width, y));
            }
        dc.Pop();
    }

    private static BitmapSource? Load(string file)
    {
        try
        {
            using var fs = File.OpenRead(file);
            var decoder = BitmapDecoder.Create(fs, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            var frame = decoder.Frames[0];
            if (frame.PixelWidth <= DecodeWidthMax)
            {
                frame.Freeze();
                return frame;
            }
            var small = new TransformedBitmap(frame, new ScaleTransform((double)DecodeWidthMax / frame.PixelWidth, (double)DecodeWidthMax / frame.PixelWidth));
            small.Freeze();
            return small;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException)
        {
            Log.Error("lab picture", e);
            return null;
        }
    }

    /// The off-white hairline the mock draws at 34 % over the picture (the picture's own colours show through).
    private static Pen MakeGridPen()
    {
        var pen = new Pen(new SolidColorBrush(Color.FromArgb(0x57, 0xFA, 0xFA, 0xFA)), 1);
        pen.Freeze();
        return pen;
    }
}
