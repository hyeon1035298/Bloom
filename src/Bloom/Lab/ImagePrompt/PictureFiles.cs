using System;
using System.IO;
using System.Linq;
using System.Windows.Media.Imaging;
using Bloom.Ai;
using Bloom.Core;

namespace Bloom.Lab;

/// The pictures a session takes in: the types the AIs read as they are, and a few more (BMP, TIFF) that go in as a PNG copy.
internal static class PictureFiles
{
    private static readonly string[] Converted = { ".bmp", ".tif", ".tiff" };

    /// A file that is there and is a picture of a type the experiment takes.
    public static bool IsPicture(string path) =>
        File.Exists(path) && (Chats.ImageType(path) is not null || Converted.Contains(Path.GetExtension(path).ToLowerInvariant()));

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
                Directory.Delete(temp, true);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException)
        {
            Log.Error("lab picture in", e);
            return null;
        }
    }
}
