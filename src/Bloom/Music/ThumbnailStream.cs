using System.IO;

namespace Bloom.Music;

/// A frozen BitmapImage can keep its StreamSource even after decoding OnLoad.
/// Release the encoded cover too: closing an ordinary MemoryStream leaves its buffer attached.
internal sealed class ThumbnailStream : MemoryStream
{
    protected override void Dispose(bool disposing)
    {
        if (disposing && CanWrite)
        {
            SetLength(0);
            Capacity = 0;
        }
        base.Dispose(disposing);
    }
}
