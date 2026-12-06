using System;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using Bloom.Core;
using Bloom.Lab;

namespace Bloom.Ui;

/// Taking the framed picture out: drawn at the chosen size, copied to the clipboard, or saved as a PNG where the user
/// picks (and kept in the session's out folder as a result).
internal static class FramesExport
{
    /// The picture framed as `s` says, at its output size (1x, 2x or 3x).
    public static BitmapSource Render(FramesSettings s, BitmapSource picture) =>
        DeviceFrameRenderer.Render(s.Spec, s.Turned, picture, s.ToOptions(s.OutputWidth));

    /// The output's size in pixels as "1600 × 2000".
    public static string SizeText(FramesSettings s)
    {
        var size = DeviceFrameRenderer.OutputSize(s.Spec, s.Turned, s.ToOptions(s.OutputWidth));
        return string.Create(CultureInfo.InvariantCulture, $"{size.Width:0} × {size.Height:0}");
    }

    /// The file name a frame is saved under: "frame-iphone-17-1600x2000.png".
    public static string FileName(FramesSettings s, BitmapSource image) =>
        string.Create(CultureInfo.InvariantCulture, $"frame-{s.Device}-{image.PixelWidth}x{image.PixelHeight}.png");

    /// Asks where, writes the PNG there and keeps a copy in the session's out folder → the result it made; null when the
    /// dialog was cancelled or the file could not be written (`error` says why then).
    public static LabResult? Save(Window owner, LabSession session, FramesSettings s, BitmapSource image, out string? error)
    {
        error = null;
        string name = FileName(s, image);
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Title = Tr("틀에 넣은 그림 저장", "Save the framed picture"),
            FileName = name,
            Filter = "PNG|*.png",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
        };
        if (dlg.ShowDialog(owner) != true) return null;
        try
        {
            DeviceFrameRenderer.SavePng(image, dlg.FileName);
            string rel = Path.Combine(LabStore.OutputsDir, name);
            string kept = Path.Combine(session.Folder, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(kept)!);
            if (!string.Equals(Path.GetFullPath(dlg.FileName), Path.GetFullPath(kept), StringComparison.OrdinalIgnoreCase)) File.Copy(dlg.FileName, kept, true);
            return new LabResult(name, rel, 1, s.Describe());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Error("frames save", e);
            error = Tr("파일을 저장하지 못했습니다. 저장 위치와 권한을 확인하고 다시 시도하세요.", "Could not save the file. Check the destination and permissions, then try again.");
            return null;
        }
    }
}
