using System;
using System.Windows.Media.Imaging;
using Bloom.Lab;

namespace Bloom.Ui;

/// The picture a frame goes round: read about as wide as the frame is drawn, and whole only to be taken out.
internal sealed class FramesCapture
{
    /// The pixels last read and the width they were read for: for the next drawing at that width, while memory is not
    /// wanted for something else.
    private WeakReference<BitmapSource>? held;
    private int heldFor;

    public FramesCapture(string file)
    {
        File = file;
        (Width, Height) = PictureFiles.Size(file);
    }

    public string File { get; }

    /// Its size in pixels; 0 when it can't be read.
    public int Width { get; }
    public int Height { get; }

    /// The frame `s` round it, `wide` pixels wide; null when it can't be read.
    public BitmapSource? Draw(FramesSettings s, int wide)
    {
        ArgumentNullException.ThrowIfNull(s);
        if (heldFor != wide || held is null || !held.TryGetTarget(out var picture))
        {
            picture = PictureFiles.Load(File, wide);
            if (picture is null) return null;
            (held, heldFor) = (new WeakReference<BitmapSource>(picture), wide);
        }
        return DeviceFrameRenderer.Render(s.Spec, s.Turned, picture, s.ToOptions(wide));
    }

    /// The frame round the whole picture at its output size; null when it can't be read.
    public BitmapSource? Take(FramesSettings s) => PictureFiles.Load(File) is { } whole ? FramesExport.Render(s, whole) : null;

    /// How much of it the screen cuts off, 0–1.
    public double Cropped(FramesSettings s) => Width > 0 ? DeviceFrameRenderer.Fit(s.Spec, s.Turned, Width, Height, s.ToOptions(s.OutputWidth)).Cropped : 0;
}
