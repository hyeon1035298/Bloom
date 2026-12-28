using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using Bloom.Native;

namespace Bloom.Search;

/// One picture as it was when the view opened. The two folders are the only history.
internal sealed record RecentCapture(string File, DateTime WrittenUtc, long Bytes, bool Lens)
{
    internal const int FolderLimit = 100;
    private FileUndo.Stamp? Identity { get; init; }
    private byte[]? Digest { get; init; }

    private static readonly Comparer<RecentCapture> ByTime = Comparer<RecentCapture>.Create((a, b) =>
        a.WrittenUtc != b.WrittenUtc ? a.WrittenUtc.CompareTo(b.WrittenUtc) : StringComparer.Ordinal.Compare(a.File, b.File));

    /// The folder may have gone to sleep. Its absence doesn't take the local copies away with it.
    internal static List<RecentCapture> Copies(string dir, CancellationToken stop) =>
        Latest(dir, App.Host.LensKeep, null, stop) ?? [];

    internal static (List<RecentCapture> Pictures, bool Unavailable) Read(string dir, List<RecentCapture> copies, CancellationToken stop)
    {
        var extra = new List<RecentCapture>(copies);
        var saved = Latest(dir, FolderLimit, extra, stop);
        if (saved is null) extra = new(copies);
        extra.RemoveAll(c => !c.Current());
        if (saved is null) return (extra, true);
        saved.AddRange(extra);
        saved.Sort(ByTime);
        saved.Reverse();
        return (saved, false);
    }

    /// Keep only the newest names, even in a folder with years of pictures. A Lens PNG saved to the folder gets
    /// another name. Compare only candidates of the same length, including a match older than the first hundred.
    private static List<RecentCapture>? Latest(string dir, int limit, List<RecentCapture>? copies, CancellationToken stop)
    {
        var newest = new PriorityQueue<RecentCapture, RecentCapture>(ByTime);
        try
        {
            stop.ThrowIfCancellationRequested();
            foreach (var file in new DirectoryInfo(dir).EnumerateFiles())
            {
                stop.ThrowIfCancellationRequested();
                if (copies is null ? !file.Extension.Equals(".png", StringComparison.OrdinalIgnoreCase) : !Detail.IsPicture(file.Name)) continue;
                RecentCapture picture;
                try
                {
                    if (Detail.IsAway(file.Attributes) || file.Length == 0) continue;
                    picture = new RecentCapture(file.FullName, file.LastWriteTimeUtc, file.Length, copies is null);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; }
                if (copies is { Count: > 0 })
                    copies.RemoveAll(c => c.Bytes == picture.Bytes && SameFile(c.File, picture.File, stop));
                if (newest.Count < limit) newest.Enqueue(picture, picture);
                else newest.EnqueueDequeue(picture, picture);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
        var result = new List<RecentCapture>(newest.Count);
        while (newest.TryDequeue(out var picture, out _))
        {
            stop.ThrowIfCancellationRequested();
            if (picture.Identify() is { } selected) result.Add(selected);
        }
        result.Reverse();
        return result;
    }

    // Only the short list needs identities. A volume without stable file IDs uses the bytes instead.
    private RecentCapture? Identify()
    {
        try
        {
            if (!Available()) return null;
            if (FileUndo.Read(File) is { } stamp) return this with { Identity = stamp };
            using var stream = System.IO.File.OpenRead(File);
            return this with { Digest = SHA256.HashData(stream) };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    private bool Available()
    {
        var f = new FileInfo(File);
        return f.Exists && !Detail.IsAway(f.Attributes) && f.LastWriteTimeUtc == WrittenUtc && f.Length == Bytes;
    }

    /// A name can disappear or be reused while the list is on screen.
    internal bool Current()
    {
        try
        {
            if (!Available()) return false;
            if (Identity is not null) return FileUndo.Read(File) == Identity;
            using var stream = Open();
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    /// Check the open object, not its path before opening. Keep it read-only through decoding or copying.
    internal FileStream Open()
    {
        var stream = System.IO.File.OpenRead(File);
        try
        {
            if (stream.Length == Bytes && (Identity is not null ? FileUndo.Read(stream.SafeFileHandle) == Identity
                : Digest is not null && Digest.AsSpan().SequenceEqual(SHA256.HashData(stream))))
            {
                stream.Position = 0;
                return stream;
            }
            throw new IOException("The selected capture changed.");
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    private static bool SameFile(string a, string b, CancellationToken stop)
    {
        if (a == b) return true;
        try
        {
            using var first = new FileStream(a, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var second = new FileStream(b, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            Span<byte> left = stackalloc byte[8192], right = stackalloc byte[8192];
            while (true)
            {
                stop.ThrowIfCancellationRequested();
                int n = first.ReadAtLeast(left, left.Length, throwOnEndOfStream: false);
                if (n != second.ReadAtLeast(right, right.Length, throwOnEndOfStream: false) || !left[..n].SequenceEqual(right[..n])) return false;
                if (n < left.Length) return true;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }
}
