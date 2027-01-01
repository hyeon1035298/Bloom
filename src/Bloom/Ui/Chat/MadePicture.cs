using System;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using Bloom.Ai;
using Bloom.Core;

namespace Bloom.Ui;

/// A picture an AI made, as its file's header tells it, without its pixels (MadePictures decodes those once it is seen):
/// how many it has, how large it is drawn where there is room, and when the file was written.
internal sealed record MadePicture(string Path, int Width, int Height, Size Own, DateTime Written)
{
    /// A picture is drawn no larger than this many of its pixels across would be.
    private const int DrawnPixels = 1000;

    /// Null for a file that is no picture, or one this PC cannot draw.
    public static MadePicture? Of(string path)
    {
        if (Chats.ImageType(path) is null) return null;
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var frame = BitmapDecoder.Create(file, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None).Frames[0];
            if (frame.PixelWidth <= 0 || frame.PixelHeight <= 0) return null;
            double drawn = Math.Min(1, (double)DrawnPixels / frame.PixelWidth);
            return new MadePicture(path, frame.PixelWidth, frame.PixelHeight, new Size(frame.Width * drawn, frame.Height * drawn), File.GetLastWriteTimeUtc(path));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException or InvalidOperationException
            or FormatException or OverflowException or System.Runtime.InteropServices.ExternalException) // as ChatView.TryLoadPicture
        {
            Log.Error("made picture", e);
            return null;
        }
    }

    /// How many pixels wide to decode it for a place `room` device pixels large, which it fits in whole or `covers`:
    /// never more than it has, and a very long one with its long side bounded.
    public int WidthFor(Size room, bool covers)
    {
        double across = room.Width / Width, down = room.Height / Height;
        double part = Math.Min(covers ? Math.Max(across, down) : Math.Min(across, down), (double)PreviewPane.MaxDecodeSide / Math.Max(Width, Height));
        return Math.Clamp((int)Math.Ceiling(Width * part), 1, Width);
    }
}
