using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using Bloom.Lab;

namespace Bloom.Ui;

/// The small pictures of the lab's lists, read in the background no wider than they are drawn and kept while the lab
/// shows. A file written again is read again.
internal sealed class StudioThumbs
{
    private readonly Dictionary<(string File, int Width), (DateTime Written, BitmapSource? Picture)> kept = new();

    /// The picture in `file` about `width` wide: at once when it is held, else when it is read (`ready`, on the UI
    /// thread; not called when it can't be read).
    public void Get(string file, int width, Action<BitmapSource> ready)
    {
        DateTime written = Written(file);
        if (kept.TryGetValue((file, width), out var have) && have.Written == written)
        {
            if (have.Picture is { } now) ready(now);
            return;
        }
        _ = Read(file, width, written, ready);
    }

    private async Task Read(string file, int width, DateTime written, Action<BitmapSource> ready)
    {
        var picture = await Task.Run(() => PictureFiles.Load(file, width));
        kept[(file, width)] = (written, picture);
        if (picture is not null) ready(picture);
    }

    /// Those read this wide leave memory: the page that shows them went.
    public void Drop(int width)
    {
        foreach (var gone in kept.Keys.Where(k => k.Width == width).ToList()) kept.Remove(gone);
    }

    public void Clear() => kept.Clear();

    private static DateTime Written(string file)
    {
        try
        {
            return File.GetLastWriteTimeUtc(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return default;
        }
    }
}
