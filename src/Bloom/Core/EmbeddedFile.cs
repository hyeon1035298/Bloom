using System.IO;
using System.IO.Compression;

namespace Bloom.Core;

/// A file built into the dll. The text ones (the language tables, the symbols, the add-on catalog, the logos) go in
/// gzipped (Bloom.csproj, BloomGzip) under their own names; this gives their bytes back as they were written, and a
/// file put in as it is (a build without that step) as it is.
internal static class EmbeddedFile
{
    /// The file named `logicalName`, unpacked; null when the build has none of that name.
    public static Stream? Open(string logicalName)
    {
        var stream = typeof(EmbeddedFile).Assembly.GetManifestResourceStream(logicalName);
        if (stream is null) return null;
        // a resource stream can seek: its first two bytes say whether it was gzipped (1F 8B)
        int a = stream.ReadByte(), b = stream.ReadByte();
        stream.Position = 0;
        return a == 0x1F && b == 0x8B ? new GZipStream(stream, CompressionMode.Decompress) : stream;
    }
}
