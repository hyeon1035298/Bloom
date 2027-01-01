using System;
using System.Collections.Concurrent;
using System.IO;
using System.Text;
using System.Threading;

namespace Bloom.Core;

/// Writes a sibling staging file before replacing the destination. Each attempt owns its staging file.
internal static class AtomicFile
{
    /// What StreamWriter writes by default (UTF-8, no byte order mark, refusing broken text), so a file written through
    /// WriteText has the same bytes it had when written through a StreamWriter.
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// Older than this, a staging file is one a killed process left (a write takes far less), not another one's under way.
    private static readonly TimeSpan Abandoned = TimeSpan.FromHours(1);

    private const string StagingSuffix = ".tmp";
    private const int StagingIdLength = 32; // Guid "N"

    private static readonly ConcurrentDictionary<string, byte> Swept = new(StringComparer.OrdinalIgnoreCase);
    private const int MaxSwept = 1024; // content-named files (clipboard pictures, site icons) would grow it without end

    /// A writer that writes in pieces (a serializer): its pieces gathered this much at a time.
    private const int Gathered = 64 * 1024;

    /// A reader that opened the file without letting it be replaced (or a virus scanner looking at it) refuses the
    /// rename for a moment: it is tried this many times, this far apart, before the write counts as failed.
    private const int MoveTries = 4;
    private static readonly TimeSpan MoveRetry = TimeSpan.FromMilliseconds(50);

    /// A backup only knows its final name after writing, when it knows whether every file could be read.
    public static void Write(string file, Action<Stream> write, bool overwrite = true, Func<string>? destination = null)
    {
        Stage(file, write, Gathered, overwrite, destination);
        SweepAbandoned(file);
    }

    /// A Save As of an existing file. Let Windows copy the file and its metadata, but never over the only
    /// good destination: a failed read or a disk filling up part way through must leave that one intact.
    public static void Copy(string source, string file, bool overwrite = true)
    {
        string staging = Staging(file);
        File.Copy(source, staging);
        try { Replace(staging, file, overwrite); }
        catch
        {
            Clean(staging, file);
            throw;
        }
        SweepAbandoned(file);
    }

    /// `durable` waits until the bytes are on the disk before the rename, so a power cut right after leaves the new
    /// file whole rather than empty: for the user's own data. Caches skip it.
    public static void WriteBytes(string file, byte[] bytes, bool durable, bool overwrite = true, Action<string>? publish = null)
    {
        PublishBytes(file, bytes, durable, overwrite, publish);
        SweepAbandoned(file);
    }

    private static void PublishBytes(string file, byte[] bytes, bool durable, bool overwrite, Action<string>? publish) => Stage(file, stream =>
    {
        stream.Write(bytes);
        if (durable) stream.Flush(flushToDisk: true);
    }, 0, overwrite, publish: publish); // one write of the whole: nothing to gather, no buffer

    public static void WriteText(string file, string text, bool durable) => WriteBytes(file, Utf8.GetBytes(text), durable);

    /// With a shared writer lock, leave the directory scan to SweepAbandoned after releasing the lock.
    internal static void PublishText(string file, string text, bool durable) => PublishBytes(file, Utf8.GetBytes(text), durable, true, null);

    private static string Staging(string file) => file + "." + Guid.NewGuid().ToString("N") + StagingSuffix;

    private static void Stage(string file, Action<FileStream> write, int bufferSize, bool overwrite, Func<string>? destination = null, Action<string>? publish = null)
    {
        string staging = Staging(file);
        bool owned = false;
        try
        {
            using (var stream = new FileStream(staging, FileMode.CreateNew, FileAccess.Write, FileShare.None, bufferSize))
            {
                owned = true;
                write(stream);
            }
            if (publish is null) Replace(staging, destination?.Invoke() ?? file, overwrite);
            else publish(staging);
            owned = false; // it is the file now: nothing left to clean up
        }
        finally
        {
            if (owned) Clean(staging, file);
        }
    }

    private static void Clean(string staging, string file)
    {
        try { File.Delete(staging); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Error("staging cleanup " + Path.GetFileName(file), e);
        }
    }

    private static void Replace(string staging, string file, bool overwrite)
    {
        for (int tried = 1; ; tried++)
        {
            try
            {
                File.Move(staging, file, overwrite);
                return;
            }
            catch (Exception e) when (tried < MoveTries && e is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(MoveRetry);
            }
        }
    }

    /// A process killed between staging and rename leaves its staging file behind, and every attempt has a name of its
    /// own, so nothing writes over it: the first write to each file in a run takes away what earlier runs left there.
    internal static void SweepAbandoned(string file)
    {
        if (Swept.Count >= MaxSwept) Swept.Clear();
        if (!Swept.TryAdd(file, 0)) return;
        try
        {
            string name = Path.GetFileName(file);
            if (Path.GetDirectoryName(file) is not { Length: > 0 } dir) return;
            var before = DateTime.UtcNow - Abandoned;
            foreach (string f in Directory.EnumerateFiles(dir, name + ".*" + StagingSuffix))
                if (IsStaging(Path.GetFileName(f), name) && File.GetLastWriteTimeUtc(f) < before) File.Delete(f);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Error("staging sweep " + Path.GetFileName(file), e);
        }
    }

    /// `candidate` has the shape of a staging file of `name`: the name, a dot, a Guid in hex and the suffix.
    internal static bool IsStaging(string candidate, string name)
    {
        if (candidate.Length != name.Length + 1 + StagingIdLength + StagingSuffix.Length) return false;
        if (!candidate.StartsWith(name + ".", StringComparison.OrdinalIgnoreCase) || !candidate.EndsWith(StagingSuffix, StringComparison.OrdinalIgnoreCase)) return false;
        foreach (char c in candidate.AsSpan(name.Length + 1, StagingIdLength))
            if (!char.IsAsciiHexDigit(c)) return false;
        return true;
    }
}
