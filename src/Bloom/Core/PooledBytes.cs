using System;
using System.Buffers;
using System.IO;
using System.Text;

namespace Bloom.Core;

/// Bytes read from a stream into an array borrowed from the shared pool (a log's tail or new lines can be hundreds of
/// KB: no new large-object array on every look). `Got` is what was read, fewer bytes when the stream ended first;
/// Dispose gives the array back, so `Got` is not kept past it.
internal ref struct PooledBytes
{
    private byte[]? rented;

    public ReadOnlySpan<byte> Got { get; private set; }

    /// Up to `count` bytes from the stream's position.
    public static PooledBytes Read(Stream stream, int count)
    {
        if (count <= 0) return default;
        var buffer = ArrayPool<byte>.Shared.Rent(count);
        int got = stream.ReadAtLeast(buffer.AsSpan(0, count), count, throwOnEndOfStream: false);
        return new PooledBytes { rented = buffer, Got = buffer.AsSpan(0, got) };
    }

    /// Up to `count` bytes from the stream's position as UTF-8 text.
    public static string Utf8(Stream stream, int count)
    {
        using var bytes = Read(stream, count);
        return Encoding.UTF8.GetString(bytes.Got);
    }

    public void Dispose()
    {
        Got = default;
        if (rented is { } array) ArrayPool<byte>.Shared.Return(array);
        rented = null;
    }
}
