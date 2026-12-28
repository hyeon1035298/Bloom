using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using Bloom.Core;

namespace Bloom.Board.Core;

/// .bloomboard: a ZIP of board.json, ops.jsonl and assets\, to carry a board off this PC. What goes out is stripped
/// for sharing (no path on this disk; linked file pins travel as their card only) and only the assets the board uses
/// go in. Reading one checks every entry name before anything is written, so no entry can land outside the folder.
internal static class BoardPackage
{
    public const string FileExtension = ".bloomboard";

    /// The most a package may unpack to.
    public const long MaxPackageBytes = 4L * 1024 * 1024 * 1024;

    /// The most entries a package ZIP may hold.
    public const int MaxEntries = 4096;

    private const long MaxJsonBytes = 256L * 1024 * 1024;
    private const string AssetsPrefix = BoardAssets.AssetsFolder + "/";

    /// Writes the board in `boardDir` (board.json plus the ops logged after it) to `zipPath`, replacing it whole.
    public static void Export(string boardDir, string zipPath, string? expectedId = null)
    {
        BoardDoc saved = BoardStore.ReadDoc(boardDir, expectedId);
        List<BoardOp> tail = BoardStore.ReadOps(boardDir);
        var reducer = new BoardReducer(saved);
        reducer.ApplyAll(tail);
        BoardDoc full = reducer.Snapshot();
        BoardDoc shared = BoardAssets.StripForShare(full);
        HashSet<string> used = BoardAssets.ReferencedAssets(shared);
        var included = new HashSet<string>(StringComparer.Ordinal);

        string target = Path.GetFullPath(zipPath);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        string staging = target + "." + Guid.NewGuid().ToString("N") + ".partial";
        try
        {
            using (var stream = new FileStream(staging, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
            {
                Add(zip, BoardStore.BoardFileName, JsonSerializer.SerializeToUtf8Bytes(shared, Json.Options));
                // The snapshot already includes the tail. Its earlier ops can still hold deleted content.
                Add(zip, BoardStore.OpsFileName, []);
                string assets = BoardAssets.AssetsDir(boardDir);
                if (Directory.Exists(assets))
                {
                    if ((new DirectoryInfo(assets).Attributes & FileAttributes.ReparsePoint) != 0)
                        throw new InvalidDataException("assets folder cannot be a link or junction");
                    foreach (string file in Directory.EnumerateFiles(assets).Order(StringComparer.Ordinal))
                    {
                        string name = Path.GetFileName(file);
                        if (!BoardAssets.IsAssetName(name) || !used.Contains(name[..64])) continue;
                        var info = new FileInfo(file);
                        if ((info.Attributes & FileAttributes.ReparsePoint) != 0)
                            throw new InvalidDataException("refused reparse-point asset: " + name);
                        if (!string.Equals(BoardAssets.HashFile(file), name[..64], StringComparison.Ordinal))
                            throw new InvalidDataException("asset content does not match its name: " + name);
                        zip.CreateEntryFromFile(file, AssetsPrefix + name, CompressionLevel.Fastest);
                        included.Add(name[..64]);
                    }
                }
                if (!used.IsSubsetOf(included)) throw new InvalidDataException("a board asset is missing");
            }
            File.Move(staging, target, overwrite: true);
        }
        catch
        {
            TryDelete(staging);
            throw;
        }
    }

    /// Unpacks a package into `targetDir` (missing or empty) and returns its board. Throws InvalidDataException for an
    /// entry name that could reach outside the folder (.., a rooted path, a drive letter), an asset whose content
    /// doesn't match its name, an entry past its size limit, or a package without board.json; then nothing is left.
    /// Entries other than board.json, ops.jsonl and assets\<sha256>.<ext> are left out.
    public static BoardDoc Import(string zipPath, string targetDir) => Import(zipPath, targetDir, out _);

    internal static BoardDoc Import(string zipPath, string targetDir, out bool removedPasswords)
    {
        string root = Path.GetFullPath(targetDir);
        if (Directory.Exists(root) && Directory.EnumerateFileSystemEntries(root).Any())
            throw new IOException("the folder to import into is not empty: " + root);
        bool created = !Directory.Exists(root);
        try
        {
            using var zip = ZipFile.OpenRead(zipPath);
            if (zip.Entries.Count > MaxEntries) throw new InvalidDataException("the package has too many entries");
            var wanted = new List<(ZipArchiveEntry Entry, string Name, string Path)>();
            var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            long total = 0;
            foreach (var entry in zip.Entries)
            {
                string name = EntryName(entry.FullName);
                string path = Inside(root, name);
                if (name.EndsWith('/')) continue;
                if (!seenNames.Add(name)) throw new InvalidDataException("the package has duplicate entry " + name);
                if (!Wanted(name)) continue;
                total += Math.Max(0, entry.Length);
                if (total > MaxPackageBytes) throw new InvalidDataException("the package unpacks to more than " + MaxPackageBytes + " bytes");
                wanted.Add((entry, name, path));
            }
            if (!wanted.Exists(w => w.Name == BoardStore.BoardFileName)) throw new InvalidDataException("the package has no " + BoardStore.BoardFileName);
            Directory.CreateDirectory(root);
            long actualTotal = 0;
            foreach (var (entry, name, path) in wanted)
            {
                bool asset = name.StartsWith(AssetsPrefix, StringComparison.Ordinal);
                long remaining = MaxPackageBytes - actualTotal;
                long entryLimit = Math.Min(asset ? BoardAssets.EmbedHardMaxBytes : MaxJsonBytes, remaining);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                string sha;
                long written;
                using (var source = entry.Open())
                using (var target = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    try
                    {
                        sha = BoardAssets.CopyHashing(source, target, entryLimit, out written);
                    }
                    catch (BoardFileTooLargeException e)
                    {
                        throw new InvalidDataException(name + " is larger than a package entry may be", e);
                    }
                }
                actualTotal += written;
                if (asset && !name.AsSpan(AssetsPrefix.Length, 64).SequenceEqual(sha))
                    throw new InvalidDataException(name + " does not hold the content its name says");
            }
            var reducer = new BoardReducer(BoardStore.ReadDoc(root));
            string opsFile = Path.Combine(root, BoardStore.OpsFileName);
            if (File.Exists(opsFile))
            {
                long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                foreach (var op in BoardStore.ReadOps(root))
                {
                    if (!Hlc.IsWithinFutureDrift(op.Hlc, nowMs)) continue;
                    if (BoardAssets.StripInboundOp(op) is { } clean) reducer.Apply(clean);
                }
            }
            // Fold the tail in staging. No superseded value from an old package becomes a new local log.
            removedPasswords = reducer.RemovedPasswords;
            BoardDoc doc = BoardAssets.StripForShare(reducer.Snapshot(), keepDeleted: true);
            BoardStore.WriteDoc(root, doc);
            if (File.Exists(opsFile)) AtomicFile.WriteBytes(opsFile, [], durable: true);
            return doc;
        }
        catch
        {
            Clear(root, created);
            throw;
        }
    }

    /// The entry's name with '/' between parts; throws InvalidDataException for one that is empty, rooted, has a drive
    /// or stream (':'), or a "." or ".." part.
    internal static string EntryName(string fullName)
    {
        if (string.IsNullOrEmpty(fullName)) throw Unsafe(fullName);
        string name = fullName.Replace('\\', '/');
        if (name.StartsWith('/') || name.Contains(':') || name.Contains('\0') || Path.IsPathRooted(name)) throw Unsafe(fullName);
        string[] parts = name.Split('/');
        for (int i = 0; i < parts.Length; i++)
        {
            if (parts[i].Length == 0 && i == parts.Length - 1 && i > 0) continue; // a folder entry's closing '/'
            if (parts[i] is "" or "." or "..") throw Unsafe(fullName);
        }
        return name;
    }

    /// The full path of `name` under `root`; throws InvalidDataException when it would fall outside it.
    internal static string Inside(string root, string name)
    {
        string folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)) + Path.DirectorySeparatorChar;
        string full = Path.GetFullPath(Path.Combine(folder, name));
        if (!full.StartsWith(folder, StringComparison.OrdinalIgnoreCase)) throw Unsafe(name);
        return full;
    }

    private static bool Wanted(string name) =>
        name is BoardStore.BoardFileName or BoardStore.OpsFileName
        || (name.StartsWith(AssetsPrefix, StringComparison.Ordinal) && BoardAssets.IsAssetName(name[AssetsPrefix.Length..]));

    private static InvalidDataException Unsafe(string? name) => new("the package has an entry that could be written outside its folder: " + name);

    private static void Add(ZipArchive zip, string name, byte[] bytes)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        using var stream = entry.Open();
        stream.Write(bytes, 0, bytes.Length);
    }

    /// Takes away what an import that failed wrote: the folder when it made it, else what it put in it.
    private static void Clear(string root, bool created)
    {
        try
        {
            if (!Directory.Exists(root)) return;
            if (created)
            {
                Directory.Delete(root, true);
                return;
            }
            foreach (string dir in Directory.EnumerateDirectories(root)) Directory.Delete(dir, true);
            foreach (string file in Directory.EnumerateFiles(root)) File.Delete(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Error("board import cleanup", e);
        }
    }

    private static void TryDelete(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Error("board export cleanup", e);
        }
    }
}
