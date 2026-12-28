using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Bloom.Core;

namespace Bloom.Board.Core;

/// A board's files: assets\<sha256>.<ext> (content-addressed, each content kept once) and thumbs\<sha256>_<size>.png
/// (made again when missing, never shared); the file pin policy; and what is taken out before a board leaves this PC.
internal static class BoardAssets
{
    /// Up to this size a dropped file is copied into the board; above it the pin links the file where it is.
    public const long EmbedAutoLimitBytes = 50L * 1024 * 1024;

    /// The most a file kept inside a board may be, even when the user asks to embed it.
    public const long EmbedHardMaxBytes = 200L * 1024 * 1024;

    public const string AssetsFolder = "assets";
    public const string ThumbsFolder = "thumbs";

    /// Fields that name a place on this PC's disk or host-private share/process wiring: left out of shared data and
    /// blocked from arriving via remote peers or packages.
    public static readonly IReadOnlySet<string> HostOnlyFields = new HashSet<string>(StringComparer.Ordinal)
    {
        "filePin.localPath",
        "markdown.linkedMdPath",
        "defaultFilePath",
        "shareConfig",
        "aiTask.threadId",
        "aiTask.labSessionId",
    };

    public static bool IsHostOnlyField(string? field) =>
        field is not null && (HostOnlyFields.Contains(field) || field.StartsWith("shareConfig.", StringComparison.Ordinal));

    /// Embedded up to 50 MB, linked where it is above.
    public static FilePinStorageMode ClassifyFilePin(long bytes) => bytes <= EmbedAutoLimitBytes ? FilePinStorageMode.Embedded : FilePinStorageMode.LocalPath;

    public static string AssetsDir(string boardDir) => Path.Combine(boardDir, AssetsFolder);

    /// assets\<sha256>.<ext>
    public static string AssetPath(string boardDir, string sha256, string extension) => Path.Combine(AssetsDir(boardDir), AssetName(sha256, extension));

    /// thumbs\<sha256>_<size>.png
    public static string ThumbPath(string boardDir, string sha256, int size)
    {
        if (!IsSha256(sha256)) throw new ArgumentException("not a lower-case SHA-256", nameof(sha256));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size);
        return Path.Combine(boardDir, ThumbsFolder, sha256 + "_" + size.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".png");
    }

    public static string AssetName(string sha256, string extension)
    {
        if (!IsSha256(sha256)) throw new ArgumentException("not a lower-case SHA-256", nameof(sha256));
        return sha256 + "." + NormalizeExtension(extension);
    }

    /// 64 lower-case hex digits.
    public static bool IsSha256(string? value)
    {
        if (value is not { Length: 64 }) return false;
        foreach (char ch in value)
            if (!char.IsAsciiDigit(ch) && ch is not (>= 'a' and <= 'f')) return false;
        return true;
    }

    /// Lower case, no dot, letters and digits only, at most 16; "bin" when nothing is left.
    public static string NormalizeExtension(string? extension)
    {
        var kept = new System.Text.StringBuilder();
        foreach (char ch in extension ?? "")
            if (char.IsAsciiLetterOrDigit(ch) && kept.Length < 16) kept.Append(char.ToLowerInvariant(ch));
        return kept.Length > 0 ? kept.ToString() : "bin";
    }

    /// assets\<sha256>.<ext> as a file name: what an asset may be called (in a board folder or a package).
    public static bool IsAssetName(string name)
    {
        if (name.Length < 66 || name[64] != '.' || !IsSha256(name[..64])) return false;
        string extension = name[65..];
        return extension.Length <= 16 && NormalizeExtension(extension) == extension;
    }

    /// The SHA-256 of a file, read as a stream, lower-case hex.
    public static string HashFile(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 1 << 16, FileOptions.SequentialScan);
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }

    /// A file pin for a file on this PC: embedded when the policy (or `modeOverride`) says so, the file then copied into
    /// assets under its SHA-256 (kept once when the same content is there already); linked otherwise, nothing copied.
    /// Embedding a file over 200 MB throws BoardFileTooLargeException.
    public static BoardFilePin ImportFile(string boardDir, string sourcePath, FilePinStorageMode? modeOverride = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(boardDir);
        ArgumentException.ThrowIfNullOrEmpty(sourcePath);
        var info = new FileInfo(sourcePath);
        if (!info.Exists) throw new FileNotFoundException("the file to pin is not there", sourcePath);
        var pin = new BoardFilePin
        {
            FileName = info.Name,
            Extension = NormalizeExtension(info.Extension),
            Bytes = info.Length,
            StorageMode = modeOverride ?? ClassifyFilePin(info.Length),
            LocalPath = info.FullName,
        };
        if (pin.StorageMode == FilePinStorageMode.Embedded)
        {
            if (info.Length > EmbedHardMaxBytes) throw new BoardFileTooLargeException(info.Length, EmbedHardMaxBytes);
            pin.Sha256 = CopyIn(boardDir, info.FullName, pin.Extension, out long copied);
            pin.Bytes = copied;
        }
        return pin;
    }

    /// The pin moved to the other storage (a new pin; `pin` is left as it is). To embedded: the linked file is copied
    /// in (200 MB at most) or, when it was embedded before, its asset is used again. To linked: the file must still
    /// be at LocalPath; the asset stays for other pins with the same content.
    public static BoardFilePin ConvertPinStorage(string boardDir, BoardFilePin pin, FilePinStorageMode target)
    {
        ArgumentNullException.ThrowIfNull(pin);
        var moved = BoardJson.Clone(pin);
        if (pin.StorageMode == target) return moved;
        if (target == FilePinStorageMode.LocalPath)
        {
            if (pin.LocalPath is not { Length: > 0 } local || !File.Exists(local))
                throw new FileNotFoundException("the pinned file is no longer on this PC", pin.LocalPath);
            moved.StorageMode = FilePinStorageMode.LocalPath;
            moved.Bytes = new FileInfo(local).Length;
            return moved;
        }
        if (pin.LocalPath is { Length: > 0 } path && File.Exists(path))
        {
            long bytes = new FileInfo(path).Length;
            if (bytes > EmbedHardMaxBytes) throw new BoardFileTooLargeException(bytes, EmbedHardMaxBytes);
            moved.Sha256 = CopyIn(boardDir, path, pin.Extension, out long copied);
            moved.Bytes = copied;
        }
        else if (!IsSha256(pin.Sha256) || !File.Exists(AssetPath(boardDir, pin.Sha256!, pin.Extension)))
            throw new FileNotFoundException("the pinned file is no longer on this PC", pin.LocalPath);
        moved.StorageMode = FilePinStorageMode.Embedded;
        return moved;
    }

    /// Copies a file into assets under its SHA-256 in one read (hashed while copied) and returns the hash. When that
    /// asset is there already the copy is dropped. Over `maxBytes` throws BoardFileTooLargeException and leaves nothing.
    public static string CopyIn(string boardDir, string sourcePath, string extension, out long bytes, long maxBytes = EmbedHardMaxBytes, BoardSession? owner = null)
    {
        string dir = AssetsDir(boardDir);
        Directory.CreateDirectory(dir);
        string staging = Path.Combine(dir, "." + Guid.NewGuid().ToString("N") + ".partial");
        try
        {
            string sha;
            using (var source = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 1 << 16, FileOptions.SequentialScan))
            using (var target = new FileStream(staging, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16))
            {
                sha = CopyHashing(source, target, maxBytes, out bytes);
            }
            string final = Path.Combine(dir, AssetName(sha, extension));
            if (File.Exists(final)) File.Delete(staging);
            else
            {
                try
                {
                    if (owner is null) File.Move(staging, final);
                    else owner.PublishAsset(() => File.Move(staging, final));
                }
                catch (IOException) when (File.Exists(final))
                {
                    File.Delete(staging); // the same content arrived at the same moment
                }
            }
            return sha;
        }
        catch
        {
            TryDelete(staging);
            throw;
        }
    }

    /// Bytes held in memory (a pasted picture) written into assets under their SHA-256 and the hash returned; kept once
    /// when the same content is there already.
    public static string WriteIn(string boardDir, byte[] bytes, string extension)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        string sha = Convert.ToHexStringLower(SHA256.HashData(bytes));
        string file = AssetPath(boardDir, sha, extension);
        if (!File.Exists(file))
        {
            Directory.CreateDirectory(AssetsDir(boardDir));
            AtomicFile.WriteBytes(file, bytes, durable: false);
        }
        return sha;
    }

    /// Copies `source` to `target` while hashing it; throws BoardFileTooLargeException past `maxBytes`.
    public static string CopyHashing(Stream source, Stream target, long maxBytes, out long bytes)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(target);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[1 << 16];
        bytes = 0;
        int read;
        while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
        {
            bytes += read;
            if (bytes > maxBytes) throw new BoardFileTooLargeException(bytes, maxBytes);
            hash.AppendData(buffer, 0, read);
            target.Write(buffer, 0, read);
        }
        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    /// The hashes of the assets the board's content needs (linked file pins left out: their bytes stay on this PC; a
    /// live card's pictures in: guests draw them from the same assets).
    public static HashSet<string> ReferencedAssets(BoardDoc doc)
    {
        ArgumentNullException.ThrowIfNull(doc);
        var hashes = new HashSet<string>(StringComparer.Ordinal);
        void Add(string? hash)
        {
            if (IsSha256(hash)) hashes.Add(hash!);
        }
        foreach (var item in doc.Items)
        {
            Add(item.Image?.AssetHash);
            Add(item.Compare?.AssetHashA);
            Add(item.Compare?.AssetHashB);
            Add(item.Typo?.AssetHash);
            if (item.FilePin is { } pin)
            {
                if (pin.StorageMode == FilePinStorageMode.Embedded) Add(pin.Sha256);
                Add(pin.PreviewThumbHash);
            }
            if (item.Ui is { } ui)
                foreach (string name in ui.Images.Values)
                    if (name is not null && IsAssetName(name)) Add(name[..64]);
        }
        foreach (var stamp in doc.Stamps) Add(stamp.CustomAssetHash);
        return hashes;
    }

    /// A copy of the board fit to leave this PC: no path on this disk anywhere (file pins keep StorageMode, so a
    /// linked pin shows as host-only, but lose LocalPath; linked .md paths and DefaultFilePath go too, also from the
    /// values kept for hidden targets). A live card keeps its program and ordinary state, never password input.
    /// `doc` is left as it is.
    public static BoardDoc StripForShare(BoardDoc doc, bool keepDeleted = false)
    {
        ArgumentNullException.ThrowIfNull(doc);
        BoardDoc copy = BoardJson.Clone(doc);
        copy.Meta.DefaultFilePath = null;
        copy.Meta.ShareConfig = null;
        foreach (var item in copy.Items)
        {
            if (item.Ui is { } ui && BoardPasswords.TryStrip(ui.Program, ui.State, out var state)) ui.State = state;
            if (item.FilePin is { } pin) pin.LocalPath = null;
            if (item.Markdown is { } markdown) markdown.LinkedMdPath = null;
            if (item.AiTask is { } aiTask)
            {
                aiTask.ThreadId = null;
                aiTask.LabSessionId = null;
            }
        }
        foreach (var clock in copy.Clocks.Values)
        {
            if (!keepDeleted && clock?.Hidden?.TryGetValue("$deleted", out var deleted) == true && deleted.ValueKind == JsonValueKind.True)
            {
                KeepDeletion(clock);
                continue;
            }
            ScrubClockMap(clock?.Hidden);
            ScrubClockMap(clock?.Extra);
        }
        // A new reader needs the deletion stamp, not the old words, pictures or attachments.
        if (!keepDeleted)
            copy.Items.RemoveAll(item =>
            {
                if (item.DeletedAt is null) return false;
                if (copy.Clocks.TryGetValue(item.Id, out var clock)) KeepDeletion(clock);
                return true;
            });
        return copy;
    }

    private static void KeepDeletion(BoardClock clock)
    {
        clock.Hidden = new() { ["$deleted"] = BoardJson.True };
        clock.Extra = null;
    }

    private static void ScrubClockMap(Dictionary<string, JsonElement>? map)
    {
        if (map is null) return;
        if (map.TryGetValue(BoardUiOps.StateField, out var state))
        {
            // Without its program a hidden state cannot be classified for sharing.
            if (!map.TryGetValue(BoardUiOps.ProgramField, out var program) || program.ValueKind != JsonValueKind.String)
                map.Remove(BoardUiOps.StateField);
            else if (BoardPasswords.TryStrip(program.GetString(), state, out var clean)) map[BoardUiOps.StateField] = clean;
        }
        foreach (string key in new List<string>(map.Keys))
            if (IsHostOnlyField(key)) map.Remove(key);
        var cleaned = new List<(string Name, JsonElement Value)>();
        foreach (var (name, value) in map)
            if (!name.Contains('.') && value.ValueKind == JsonValueKind.Object && TryScrub(name, value, out var scrubbed)) cleaned.Add((name, scrubbed));
        foreach (var (name, value) in cleaned) map[name] = value;
    }

    /// Drops remote SetField ops that touch host-only fields and scrubs host-only properties out of inbound payloads.
    public static BoardOp? StripInboundOp(BoardOp op)
    {
        ArgumentNullException.ThrowIfNull(op);
        if (op.Kind == OpKind.SetField && IsHostOnlyField(op.Field)) return null;
        return StripHostFields(op); // the reducer checks password bindings against the receiving board
    }

    /// The op fit to leave this PC: host-only fields emptied out of what it writes.
    public static BoardOp StripOpForShare(BoardOp op)
    {
        ArgumentNullException.ThrowIfNull(op);
        return StripHostFields(BoardPasswords.Strip(op, null));
    }

    private static BoardOp StripHostFields(BoardOp op)
    {
        if (op.Kind == OpKind.SetField && op.Field is { } field)
        {
            if (IsHostOnlyField(field)) return op with { Value = BoardJson.Null };
            if (!field.Contains('.') && op.Value is { ValueKind: JsonValueKind.Object } value && TryScrub(field, value, out var scrubbed))
                return op with { Value = scrubbed };
            return op;
        }
        if (OpKinds.IsUpsert(op.Kind) && op.Value is { ValueKind: JsonValueKind.Object } entity && TryScrub("", entity, out var clean))
            return op with { Value = clean };
        return op;
    }

    /// `value` (the field `prefix`, or a whole entity when it is empty) without its host-only fields; false when it had none.
    private static bool TryScrub(string prefix, JsonElement value, out JsonElement scrubbed)
    {
        scrubbed = value;
        if (JsonNode.Parse(value.GetRawText()) is not JsonObject root) return false;
        bool removed = Scrub(root, prefix);
        if (prefix.Length == 0)
            foreach (var (name, child) in root)
                if (child is JsonObject inner) removed |= Scrub(inner, name);
        if (removed) scrubbed = BoardJson.Parse(root.ToJsonString());
        return removed;
    }

    private static bool Scrub(JsonObject node, string prefix)
    {
        var drop = new List<string>();
        foreach (var (name, _) in node)
            if (IsHostOnlyField(prefix.Length == 0 ? name : prefix + "." + name)) drop.Add(name);
        foreach (string name in drop) node.Remove(name);
        return drop.Count > 0;
    }

    private static void TryDelete(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // left as a .partial: nothing reads those
        }
    }
}

/// A file too large to keep inside a board (the 200 MB cap), or a package entry past its limit.
internal sealed class BoardFileTooLargeException(long bytes, long limit)
    : IOException($"{bytes} bytes is over the {limit} byte limit for a file kept inside a board")
{
    public long Bytes { get; } = bytes;

    public long Limit { get; } = limit;
}
