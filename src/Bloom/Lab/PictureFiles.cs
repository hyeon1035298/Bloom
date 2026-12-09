using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Media.Imaging;
using Bloom.Ai;
using Bloom.Core;

namespace Bloom.Lab;

/// The pictures the lab's experiments take in: the types the AIs read as they are, and a few more (BMP, TIFF) that go in
/// as a PNG copy; reading one for the screen and its size from its header.
internal static class PictureFiles
{
    private static readonly string[] Converted = { ".bmp", ".tif", ".tiff" };

    /// Every picture type taken, as extensions ("*.png" and so on in Filter).
    public static readonly string[] Extensions = { ".png", ".jpg", ".jpeg", ".webp", ".gif", ".bmp", ".tif", ".tiff" };

    /// The file picker's filter for one of them.
    public static string Filter
    {
        get
        {
            string types = string.Join(";", Extensions.Select(e => "*" + e));
            return Tr("이미지", "Pictures") + "|" + types;
        }
    }

    /// Whether a file of this name is a picture type taken (whether it is there or not).
    public static bool IsPictureName(string path) => Extensions.Contains(Path.GetExtension(path).ToLowerInvariant());

    /// A file that is there and is a picture of a type the experiment takes.
    public static bool IsPicture(string path) =>
        File.Exists(path) && (Chats.ImageType(path) is not null || Converted.Contains(Path.GetExtension(path).ToLowerInvariant()));

    /// The pictures among `files`, in their order.
    public static List<string> Only(IEnumerable<string> files) => files.Where(IsPicture).ToList();

    /// Copies the picture into the session's in\ (a BMP or TIFF as a PNG) → its path relative to the session folder, or
    /// null when it can't be read. The session is saved.
    public static string? AddTo(LabSession s, string path)
    {
        try
        {
            if (Chats.ImageType(path) is not null) return LabStore.AddInput(s, path);
            string temp = Path.Combine(Path.GetTempPath(), "bloom-lab-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temp);
            try
            {
                string png = Path.Combine(temp, Path.GetFileNameWithoutExtension(path) + ".png");
                var encoder = new PngBitmapEncoder();
                using (var input = File.OpenRead(path))
                    encoder.Frames.Add(BitmapFrame.Create(BitmapDecoder.Create(input, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0]));
                using (var output = File.Create(png)) encoder.Save(output);
                return LabStore.AddInput(s, png);
            }
            finally
            {
                try
                {
                    Directory.Delete(temp, true);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    Log.Error("lab picture in: temp", e); // the copy is in the session already: only the temp folder stays
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException)
        {
            Log.Error("lab picture in", e);
            return null;
        }
    }

    /// The picture read whole and frozen (the file stays free and a file written again under the same name is read
    /// again); decoded no wider than `maxWidth` when that is set and the picture is wider. Null when it can't be read.
    public static BitmapSource? Load(string path, int maxWidth = 0)
    {
        if (!File.Exists(path)) return null;
        try
        {
            int width = maxWidth > 0 ? Size(path).W : 0;
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            if (width > maxWidth) image.DecodePixelWidth = maxWidth;
            image.UriSource = new Uri(path);
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or InvalidOperationException or FileFormatException or UriFormatException or ArgumentException or OverflowException)
        {
            Log.Error("lab picture", e);
            return null;
        }
    }

    /// The picture's pixel size from its header, without decoding it; 0 × 0 when it can't be read.
    public static (int W, int H) Size(string path)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var frame = BitmapDecoder.Create(fs, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0];
            return (frame.PixelWidth, frame.PixelHeight);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException or ArgumentException or InvalidOperationException)
        {
            return (0, 0);
        }
    }
}
