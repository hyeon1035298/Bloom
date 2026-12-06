using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media.Imaging;
using Bloom.Ai;
using Bloom.Core;

namespace Bloom.Ui;

/// The pictures the frame experiment takes: which files count, reading one for drawing, and the file picker.
internal static class FramesPicture
{
    /// The files among `files` that are pictures it can frame (PNG, JPG, GIF, WebP).
    public static List<string> Only(IEnumerable<string> files) => files.Where(f => File.Exists(f) && Chats.ImageType(f) is not null).ToList();

    /// The picture read whole and frozen (the file stays free), or null when it can't be read.
    public static BitmapSource? Load(string path)
    {
        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            image.UriSource = new Uri(path);
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or InvalidOperationException or FileFormatException or UriFormatException)
        {
            Log.Error("frames picture", e);
            return null;
        }
    }

    /// The Windows file picker for one picture; null when cancelled.
    public static string? Pick(Window owner)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = Tr("틀에 넣을 그림", "Picture to put in a frame"),
            Filter = Tr("그림|*.png;*.jpg;*.jpeg;*.gif;*.webp", "Pictures|*.png;*.jpg;*.jpeg;*.gif;*.webp"),
        };
        return dlg.ShowDialog(owner) == true ? dlg.FileName : null;
    }

    /// The pictures on the clipboard or in its copied files (Ctrl+V); empty when it holds neither.
    public static List<string> FromClipboard() => ChatAttach.FromClipboard() is { } files ? Only(files) : new List<string>();
}
