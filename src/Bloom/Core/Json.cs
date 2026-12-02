using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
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
    };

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
    public static T Load<T>(string file) where T : new()
    {
        string path = Path.GetFullPath(file);
        string text;
        try
        {
            if (!File.Exists(path))
            {
                Unblock(path);
                return new T();
            }
            text = ReadRetrying(() => File.ReadAllText(path));
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            Unblock(path);
            return new T();
        }
        catch (Exception e)
        {
            Block(path, e);
            return new T();
        }
        Unblock(path);
        try
        {
            return JsonSerializer.Deserialize<T>(text, Options) ?? new T();
        }
        catch (Exception e)
        {
            Log.Error("json load " + Path.GetFileName(file), e);
            try
            {
                File.Copy(file, file + ".broken", true);
            }
            catch
            {
                /* keep going with defaults */
            }
        }
        return new T();
    }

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
            return TrySaveText(file, JsonSerializer.Serialize(value, Options));
        }
        catch (Exception e)
        {
            Log.Error("json save " + Path.GetFileName(file), e);
            return false;
        }
    }

    /// Save for a Saver: true when the file was written or another try can't help, so the saver stops trying. A file
    /// that did not read at start waits for a new Load, and a value that can't be made into JSON fails the same way
    /// every time (logged once per change).
    internal static bool SaveSettled<T>(string file, T value)
    {
        string text;
        try
        {
            text = JsonSerializer.Serialize(value, Options);
        }
        catch (Exception e)
        {
            Log.Error("json save " + Path.GetFileName(file), e);
            return true;
        }
        return TrySaveText(file, text) || IsBlocked(file);
    }

    /// Commit an already captured snapshot; callers may write it away from the owning UI thread.
    internal static void SaveText(string file, string text) => _ = TrySaveText(file, text);

    /// The file did not read at start and is kept as it is this run (see Load): a saver counts it as settled.
    internal static bool IsBlocked(string file)
    {
        string path = Path.GetFullPath(file);
        lock (Blocked) return Blocked.ContainsKey(path);
    }

    /// SaveText that tells whether the file was written: false when it was refused (see Load) or the write failed.
    internal static bool TrySaveText(string file, string text)
    {
        string path = Path.GetFullPath(file);
        if (Refused(path)) return false;
        try
        {
            AtomicFile.WriteText(path, text, durable: true);
        }
        catch (Exception e)
        {
            bool first;
            lock (Failing) first = Failing.Add(path);
            if (first) Log.Error("json save " + Path.GetFileName(file), e);
            return false;
        }
        lock (Failing) Failing.Remove(path);
        return true;
    }
}
