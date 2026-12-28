using System;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Security.Cryptography;

namespace Bloom.Ai;

/// A read-only view for one counting pass. No pointers are kept in the index between passes: only offsets.
/// The base is replaced as a whole, never shortened or changed while it is mapped.
internal sealed unsafe class TokenImage : IDisposable
{
    private readonly MemoryMappedViewStream view;
    private byte* start;

    public TokenImage(FileStream file)
    {
        if (file.Length is < 64 or > int.MaxValue) throw new InvalidDataException("token base size");
        using var map = MemoryMappedFile.CreateFromFile(file, null, 0, MemoryMappedFileAccess.Read, HandleInheritability.None, leaveOpen: true);
        view = map.CreateViewStream(0, file.Length, MemoryMappedFileAccess.Read);
        view.SafeMemoryMappedViewHandle.AcquirePointer(ref start);
    }

    public Stream Stream => view;

    public ReadOnlySpan<byte> Bytes
    {
        get
        {
            ObjectDisposedException.ThrowIf(start == null, this);
            return new ReadOnlySpan<byte>(start + view.PointerOffset, (int)view.Length);
        }
    }

    public void Verify()
    {
        var bytes = Bytes;
        Span<byte> check = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(bytes[..^check.Length], check);
        if (!check.SequenceEqual(bytes[^check.Length..])) throw new InvalidDataException("token base checksum");
    }

    public void Dispose()
    {
        if (start == null) return;
        view.SafeMemoryMappedViewHandle.ReleasePointer();
        start = null;
        view.Dispose();
    }
}
