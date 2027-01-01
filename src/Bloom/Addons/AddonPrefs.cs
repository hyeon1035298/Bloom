using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using Bloom.Core;

namespace Bloom.Addons;

/// A JSON file in an add-on's data folder where the add-on keeps its window's settings, which Bloom changes too
/// (settings.schema.json's "file"). Read again whenever it changed on disk. A change touches only its own field: on
/// writing, the file is read fresh, the waiting changes are put in and the whole is written by rename, so the add-on's
/// other fields (and what it wrote in the meantime) stay. A run of changes is written at most ten times a second. While the
/// file is there but cannot be read, nothing is written (that would put only the waiting changes in place of the add-on's
/// fields): the changes wait and the write is tried again a second later. A write that fails keeps them waiting the
/// same way.
internal sealed class AddonPrefs
{
    private readonly string file;
    private readonly object gate = new();
    private readonly List<(string[] path, JsonNode value)> pending = new();
    private JsonObject now = new();
    private (DateTime time, long length) seen;
    private bool unread; // the last read of an existing file failed
    private bool unwritten; // the last write failed
    private long? refusedSince;
    private Timer? timer;

    private static readonly TimeSpan WriteEvery = TimeSpan.FromMilliseconds(100); // each write waits for the disk
    private static readonly TimeSpan RetryEvery = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan Handover = 3 * RetryEvery;
    private const int SharingViolation = unchecked((int)0x80070020);

    public AddonPrefs(string file) => this.file = file;

    public string File => file;

    /// The value at `path` (a top-level field, then names inside it), with the waiting changes; null when not there.
    public JsonNode? Get(params string[] path)
    {
        lock (gate)
        {
            Refresh();
            JsonNode? node = now;
            foreach (string name in path) node = node is JsonObject o ? o[name] : null;
            return node?.DeepClone();
        }
    }

    public void Set(string[] path, JsonNode value)
    {
        lock (gate)
        {
            Refresh();
            pending.Add((path, value.DeepClone()));
            Put(now, path, value.DeepClone());
            timer ??= new Timer(_ => Flush(), null, WriteEvery, Timeout.InfiniteTimeSpan);
        }
    }

    /// What is waiting goes to the file now.
    public void Flush()
    {
        lock (gate)
        {
            timer?.Dispose();
            timer = null;
            if (pending.Count == 0) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                Exception? failure;
                using (var writer = TryLock())
                {
                    if (writer is null) return;
                    failure = Fresh(true);
                    if (failure is null)
                    {
                        AtomicFile.PublishText(file, now.ToJsonString(), durable: true);
                        seen = Stamp();
                    }
                }
                if (failure is not null)
                {
                    ReadFailed(failure);
                    return;
                }
                pending.Clear();
                unwritten = false;
                AtomicFile.SweepAbandoned(file);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                if (!unwritten) Log.Error("add-on prefs " + Path.GetFileName(file), e); // once per run of failures
                StoreIssue.Report(file, writing: true);
                unwritten = true;
            }
            finally
            {
                if (pending.Count != 0) timer = new Timer(_ => Flush(), null, RetryEvery, Timeout.InfiniteTimeSpan);
            }
        }
    }

    // The add-on may rename this file over its preferences. Never truncate it or delete it by name.
    private FileStream? TryLock()
    {
        try { return new FileStream(file + ".tmp", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None); }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException { HResult: SharingViolation })
        {
            if (!InHandover()) throw;
            return null;
        }
    }

    // A writer may still hold either the lock or the renamed preferences. Opening the lock
    // alone is not a successful handover: the read under it must succeed as well.
    private bool InHandover()
    {
        refusedSince ??= Stopwatch.GetTimestamp();
        return Stopwatch.GetElapsedTime(refusedSince.Value) < Handover;
    }

    private void Refresh()
    {
        if (Fresh(false) is { } failure) ReadFailed(failure);
    }

    private void ReadFailed(Exception failure)
    {
        if (failure is IOException { HResult: SharingViolation })
        {
            if (InHandover()) return;
        }
        else refusedSince = null;
        if (!unread) Log.Error("add-on prefs " + Path.GetFileName(file), failure); // once per run of failures
        StoreIssue.Report(file);
        unread = true;
    }

    /// Reads the file again when it changed (`force`: always), then puts the waiting changes back on top. A missing
    /// file reads as {}. A read that fails (not JSON, not an object, locked) keeps what was read before and is tried
    /// again on the next call; `unread` says so until a read works.
    private Exception? Fresh(bool force)
    {
        var stamp = Stamp();
        if (!force && !unread && stamp == seen) return null;
        JsonObject read = new();
        try
        {
            read = JsonNode.Parse(System.IO.File.ReadAllText(file), documentOptions: new JsonDocumentOptions { AllowDuplicateProperties = false }) as JsonObject
                ?? throw new JsonException("not a JSON object");
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { /* a new file */ }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            return e;
        }
        refusedSince = null;
        unread = false;
        seen = stamp;
        foreach (var (path, value) in pending) Put(read, path, value.DeepClone());
        now = read;
        return null;
    }

    private (DateTime time, long length) Stamp()
    {
        var info = new FileInfo(file);
        return info.Exists ? (info.LastWriteTimeUtc, info.Length) : (default, -1);
    }

    /// `value` at `path`, making the objects on the way.
    private static void Put(JsonObject root, string[] path, JsonNode value)
    {
        var o = root;
        for (int i = 0; i < path.Length - 1; i++)
        {
            if (o[path[i]] is not JsonObject inner)
            {
                inner = new JsonObject();
                o[path[i]] = inner;
            }
            o = inner;
        }
        o[path[^1]] = value;
    }
}
