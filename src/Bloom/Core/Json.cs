using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using System.Threading;

namespace Bloom.Core;

internal static class Json
{
    public static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        TypeInfoResolver = StoreTypes.Resolver,
    };

    internal static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Options);

    // An explicit null for a non-null property would otherwise survive loading and fail when the store is used.
    internal static readonly JsonSerializerOptions StoreOptions = new(Options)
    {
        RespectNullableAnnotations = true,
        AllowDuplicateProperties = false,
        Converters = { new StoredDouble() },
        TypeInfoResolver = StoreTypes.Resolver.WithAddedModifier(CheckEntries),
    };

    // Nullable annotations stop at a collection's boundary. Lists of store entries and lookup tables also need
    // real entries: a null in the middle would otherwise fail the first time e.g. a note or a shortcut is used.
    internal static void CheckEntries(JsonTypeInfo info)
    {
        foreach (var property in info.Properties)
        {
            var type = property.PropertyType;
            // Unknown settings are kept as raw JSON. A broken string in one is not decoded until the
            // next save, so check that these fields alone can be written before accepting the file.
            if (property.IsExtensionData && property.Get is { } get)
                info.OnDeserialized += owner =>
                {
                    if (get(owner) is Dictionary<string, JsonElement> { Count: > 0 } extra)
                        JsonSerializer.Serialize(Stream.Null, extra, Options);
                };
            // ColorBook.Cleaned salvages valid colours and shares from partly filled palettes itself.
            if ((info.Type == typeof(ColorBook) || info.Type == typeof(SavedPalette)) && type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>))
            {
                property.IsSetNullable = true;
                continue;
            }
            // An unrelated object or a renamed list must not silently turn into an empty, writable store.
            if (property.Name == "items" && (info.Type == typeof(Notes) || info.Type == typeof(Timers) ||
                info.Type == typeof(Favorites) || info.Type == typeof(AppNames) || info.Type == typeof(HiddenResults) ||
                info.Type == typeof(Usage) || info.Type == typeof(Search.Quicklinks) || info.Type == typeof(Search.UserCommands) ||
                info.Type == typeof(Clip.ClipFile)) || property.Name == "lines" && info.Type == typeof(QueryMemory) ||
                property.Name == "others" && info.Type == typeof(HomeBook.Book))
                property.IsRequired = true;
            if (property.Set is not { } set || !type.IsGenericType || type.GenericTypeArguments[^1].IsValueType) continue;
            if (type.GetGenericTypeDefinition() == typeof(List<>) && type != typeof(List<HomeWidget>))
                property.Set = (owner, value) =>
                {
                    if (value is IList list && list.Contains(null)) throw new JsonException("null list entry");
                    set(owner, value);
                };
            else if (type.GetGenericTypeDefinition() == typeof(Dictionary<,>))
                property.Set = (owner, value) =>
                {
                    if (value is IDictionary map)
                        foreach (object? entry in map.Values)
                            if (entry is null) throw new JsonException("null dictionary entry");
                    set(owner, value);
                };
        }
    }

    /// One complete record after a crash-cut tail. Check and append on the same handle, with no second writer.
    internal static void AppendLine(string file, string line)
    {
        using var stream = new FileStream(file, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read);
        AppendLine(stream, line);
    }

    internal static void AppendLine(FileStream stream, string line)
    {
        bool cut = false;
        if (stream.Length > 0)
        {
            stream.Seek(-1, SeekOrigin.End);
            cut = stream.ReadByte() != '\n';
        }
        stream.Write(Encoding.UTF8.GetBytes((cut ? "\n" : "") + line + "\n"));
    }

    /// A read that fails because another program holds the file (antivirus, a sync client) is tried again a moment later.
    private const int ReadTries = 5;
    private static readonly TimeSpan ReadRetry = TimeSpan.FromMilliseconds(50);

    /// Full paths whose file is there but could not be read: the store runs on defaults, and writing those defaults would
    /// replace what the user has. The value says whether a refused write was already logged.
    private static readonly Dictionary<string, bool> Blocked = new(StringComparer.OrdinalIgnoreCase);

    /// Full paths whose last write failed, so a run of failures is logged once.
    private static readonly HashSet<string> Failing = new(StringComparer.OrdinalIgnoreCase);

    /// The file's value; defaults when it is missing, broken (a .broken copy is kept, and the defaults may be saved over
    /// it) or can't be read (then nothing is saved over it until a later Load reads it).
    public static T Load<T>(string file) where T : new() => Load<T>(file, out _);

    internal static T Load<T>(string file, out bool missing) where T : new()
    {
        missing = false;
        string path = Path.GetFullPath(file);
        byte[] bytes;
        try
        {
            bytes = ReadRetrying(() => File.ReadAllBytes(path));
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            missing = true;
            Unblock(path);
            return new T();
        }
        catch (Exception e)
        {
            Block(path, e);
            return new T();
        }
        try
        {
            T value = Deserialize<T>(bytes, StoreOptions, out bool damaged) ?? throw new JsonException("null store");
            if (value is IList list && list.Contains(null)) throw new JsonException("null list entry");
            if (value is IDictionary map)
                foreach (object? entry in map.Values)
                    if (entry is null) throw new JsonException("null dictionary entry");
            if (damaged && !StoreIssue.KeepBroken(path))
            {
                Block(path, new JsonException("damaged text"));
                return value;
            }
            Unblock(path);
            return value;
        }
        catch (JsonException e)
        {
            Log.Error("json load " + Path.GetFileName(file), e);
            if (StoreIssue.KeepBroken(path)) Unblock(path);
            else Block(path, e);
        }
        catch (Exception e) { Block(path, e); } // not known to be bad data
        return new T();
    }

    /// Times kept as Unix milliseconds must also be displayable as dates.
    internal static void CheckTime(long time)
    {
        if (time < DateTimeOffset.MinValue.ToUnixTimeMilliseconds() || time > DateTimeOffset.MaxValue.ToUnixTimeMilliseconds())
            throw new JsonException("time outside the calendar");
    }

    /// The JSON read from the file's bytes as they are (no text made of them first). A file that isn't plain UTF-8 (a
    /// UTF-16 or UTF-32 mark, broken bytes) is read as File.ReadAllText reads it: decoded by its mark, broken bytes
    /// replaced.
    internal static T? Deserialize<T>(byte[] bytes, JsonSerializerOptions? options = null) => Deserialize<T>(bytes, options, out _);

    internal static T? Deserialize<T>(byte[] bytes, JsonSerializerOptions? options, out bool damaged)
    {
        ReadOnlySpan<byte> json = bytes;
        if (json.StartsWith(Utf8Mark)) json = json[Utf8Mark.Length..];
        damaged = false;
        if (json.StartsWith(Utf16LeMark) || json.StartsWith(Utf16BeMark) || json.StartsWith(Utf32BeMark))
        {
            try { return JsonSerializer.Deserialize<T>(ReadMarked(bytes), options ?? Options); }
            catch (DecoderFallbackException) { /* salvage the text below, keeping the original */ }
        }
        else if (System.Text.Unicode.Utf8.IsValid(json)) return JsonSerializer.Deserialize<T>(json, options ?? Options);
        damaged = true;
        using var reader = new StreamReader(new MemoryStream(bytes), Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return JsonSerializer.Deserialize<T>(reader.ReadToEnd(), options ?? Options);
    }

    private static string ReadMarked(byte[] bytes) => ReadStrictText(() => new MemoryStream(bytes));

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: true, throwOnInvalidBytes: true);

    // A UTF-16 or UTF-32 mark makes StreamReader switch to a forgiving decoder. Reopen only
    // those streams with the same encoding but no substitution, including non-seekable zip entries.
    internal static string ReadStrictText(Func<Stream> open)
    {
        using var reader = new StreamReader(open(), StrictUtf8);
        _ = reader.Peek();
        if (ReferenceEquals(reader.CurrentEncoding, StrictUtf8)) return reader.ReadToEnd();
        var strict = (Encoding)reader.CurrentEncoding.Clone();
        strict.DecoderFallback = DecoderFallback.ExceptionFallback;
        using var marked = new StreamReader(open(), strict, detectEncodingFromByteOrderMarks: false);
        return marked.ReadToEnd();
    }

    private static ReadOnlySpan<byte> Utf8Mark => [0xEF, 0xBB, 0xBF];
    private static ReadOnlySpan<byte> Utf16LeMark => [0xFF, 0xFE]; // UTF-32 LE's mark starts the same
    private static ReadOnlySpan<byte> Utf16BeMark => [0xFE, 0xFF];
    private static ReadOnlySpan<byte> Utf32BeMark => [0x00, 0x00, 0xFE, 0xFF];

    /// `read`, tried again a few times while the file is held by another program; the last failure is thrown.
    internal static T ReadRetrying<T>(Func<T> read)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                return read();
            }
            catch (Exception e) when (attempt < ReadTries && Held(e))
            {
                Thread.Sleep(ReadRetry);
            }
        }
    }

    /// A failure another try may get past: not a file or folder that is not there.
    private static bool Held(Exception e) => e is (IOException or UnauthorizedAccessException) and not (FileNotFoundException or DirectoryNotFoundException);

    private static void Block(string path, Exception e)
    {
        lock (Blocked)
        {
            if (Blocked.ContainsKey(path)) return;
            Blocked[path] = false;
        }
        Log.Error("json load " + Path.GetFileName(path) + ", not saving over it", e);
        StoreIssue.Report(path);
    }

    private static void Unblock(string path)
    {
        lock (Blocked) Blocked.Remove(path);
    }

    /// The path could not be read when loaded, so a write is refused (logged the first time).
    private static bool Refused(string path)
    {
        lock (Blocked)
        {
            if (!Blocked.TryGetValue(path, out bool logged)) return false;
            if (logged) return true;
            Blocked[path] = true;
        }
        Log.Write("json save " + Path.GetFileName(path) + ": not saved, the file could not be read when loaded");
        return true;
    }

    /// Write-then-rename so a crash never leaves half a file. Returns whether the file was written; a failure is logged.
    public static bool Save<T>(string file, T value)
    {
        try
        {
            return TrySaveBytes(file, JsonSerializer.SerializeToUtf8Bytes(value, Options));
        }
        catch (Exception e)
        {
            WriteFailed(file, e);
            return false;
        }
    }

    /// Save for a Saver: true when the file was written or another try can't help, so the saver stops trying. A file
    /// that did not read at start waits for a new Load. The value is made into JSON under the store's gate and written outside it,
    /// so the store's readers don't wait for the disk; the saver runs one write at a time, so they land in order.
    internal static bool SaveSettled<T>(string file, T value, object gate)
    {
        byte[] json;
        try
        {
            lock (gate) json = JsonSerializer.SerializeToUtf8Bytes(value, Options);
        }
        catch (Exception e)
        {
            WriteFailed(file, e);
            return false;
        }
        return TrySaveBytes(file, json) || IsBlocked(file);
    }

    /// Commit an already captured snapshot; callers may write it away from the owning UI thread.
    internal static void SaveText(string file, string text) => _ = TrySaveText(file, text);

    /// The file did not read at start and is kept as it is this run (see Load): a saver counts it as settled.
    internal static bool IsBlocked(string file)
    {
        string path = Path.GetFullPath(file);
        lock (Blocked) return Blocked.ContainsKey(path);
    }

    /// An export or import must not use an older file after a failed flush.
    internal static bool Unwritten(string file)
    {
        lock (Failing) return Failing.Contains(Path.GetFullPath(file));
    }

    internal static void WriteFailed(string file, Exception e)
    {
        string path = Path.GetFullPath(file);
        lock (Failing)
            if (!Failing.Add(path)) return;
        Log.Error("json save " + Path.GetFileName(path), e);
        StoreIssue.Report(path, writing: true);
    }

    /// SaveText that tells whether the file was written: false when it was refused (see Load) or the write failed.
    /// `durable` false for a file other programs read that the next write replaces anyway (see AtomicFile.WriteBytes).
    internal static bool TrySaveText(string file, string text, bool durable = true) => TryWrite(file, path => AtomicFile.WriteText(path, text, durable));

    /// TrySaveText for JSON already made as UTF-8 (the same bytes WriteText writes for its text).
    internal static bool TrySaveBytes(string file, byte[] utf8) => TryWrite(file, path => AtomicFile.WriteBytes(path, utf8, durable: true));

    private static bool TryWrite(string file, Action<string> write)
    {
        string path = Path.GetFullPath(file);
        if (Refused(path)) return false;
        try
        {
            write(path);
        }
        catch (Exception e)
        {
            WriteFailed(path, e);
            return false;
        }
        lock (Failing) Failing.Remove(path);
        return true;
    }
}
