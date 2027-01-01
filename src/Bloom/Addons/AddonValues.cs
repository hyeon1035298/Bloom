using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using Bloom.Core;

namespace Bloom.Addons;

/// The values the user changed for an add-on, as one flat map ("group.key" → number, true/false, text): kept with
/// Bloom's settings (the user's file) and written for the runtime (values.json), which reads it again on each change.
/// A value back at its default is dropped, so the runtime falls back to its own default for it. A change goes to
/// values.json at once, those of a run (a slider being dragged) at most once each WriteEvery, and to the user's file,
/// which is waited on until it is on the disk, once the run stops. A setting the schema puts in a file of the add-on's
/// own (its window's settings) is read from and written to that file instead (AddonPrefs), default or not.
internal sealed class AddonValues
{
    private readonly string userFile, valuesFile;
    private readonly AddonSchema schema;
    private readonly object gate = new();
    private readonly object writeGate = new(); // Flush's, outside `gate`: Set never waits on a write
    private readonly Dictionary<string, AddonPrefs> files = new(StringComparer.OrdinalIgnoreCase);
    private JsonObject map = new();
    private readonly HashSet<string> changed = new();
    private bool unread;
    private Timer? pending, settle;
    private long written; // when a write last took the values
    private readonly Action<AddonValues>? taskbarChanged;
    private TaskbarMode.Route published;

    /// Between two writes of values.json while a run of changes goes on: a drag looks smooth on the taskbar, and an
    /// add-on is not made to read its settings again for every step of it.
    public static readonly TimeSpan WriteEvery = TimeSpan.FromMilliseconds(50);

    /// A change waits this long for the ones made with it (a finished look, an undo), so they go out in one write. A
    /// timer tick that cuts it short only sends the rest with the next one.
    private static readonly TimeSpan Together = TimeSpan.FromMilliseconds(10);

    /// How long after the last change the user's file is written: once a run of changes has stopped, so the wait for the
    /// disk comes once and not with each of values.json's writes.
    public static readonly TimeSpan SaveAfter = TimeSpan.FromMilliseconds(400);

    public AddonValues(string userFile, string valuesFile, AddonSchema schema, Action<AddonValues>? taskbarChanged = null)
    {
        this.userFile = userFile;
        this.valuesFile = valuesFile;
        this.schema = schema;
        if (taskbarChanged is not null && TaskbarMode.Supported(schema)) this.taskbarChanged = taskbarChanged;
        Reload();
    }

    internal TaskbarMode.Route TaskbarRoute
    {
        get { lock (gate) return TaskbarMode.Read(schema, map); }
    }

    /// Only the snapshot that reached both files can be used for a host switch.
    internal TaskbarMode.Route PublishedTaskbar
    {
        get { lock (writeGate) return published; }
    }

    /// At startup the runtime copy may be missing or stale. Serialize its repair with the two write timers.
    internal TaskbarMode.Route PrepareTaskbar()
    {
        lock (writeGate)
        {
            Flush();
            lock (gate)
                if (changed.Count != 0 && TaskbarRoute != published) throw new IOException("Taskbar choice not saved");
            var read = Read(userFile) ?? throw new IOException("Taskbar settings unavailable");
            if (!AddonHub.WriteValues(valuesFile, read)) throw new IOException("Taskbar values unavailable");
            return published = TaskbarMode.Read(schema, read);
        }
    }

    /// Read again from the user's file.
    public void Reload()
    {
        lock (writeGate)
        {
            var read = Read(userFile);
            lock (gate)
            {
                unread = read is null;
                if (read is not null)
                {
                    if (taskbarChanged is not null) published = TaskbarMode.Read(schema, read);
                    Merge(read);
                }
            }
        }
    }

    // Missing is a fresh install; a locked or damaged file must not seed either file with defaults.
    internal static JsonObject? Read(string file, bool retry = false)
    {
        try
        {
            return JsonNode.Parse(File.ReadAllText(file), documentOptions: new JsonDocumentOptions { AllowDuplicateProperties = false }) as JsonObject
                ?? throw new JsonException("not a JSON object");
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { return new(); }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            if (!retry) Log.Error("add-on values", e);
            StoreIssue.Report(file);
            return null;
        }
    }

    private void Merge(JsonObject read)
    {
        foreach (string key in changed)
            if (map[key] is { } value) read[key] = value.DeepClone();
            else read.Remove(key);
        map = read;
    }

    /// The value set, else the schema's default.
    public JsonNode? Get(string key)
    {
        if (InFile(key) is { } item) return Prefs(item).Get(item.Field!) ?? item.Default.DeepClone();
        lock (gate)
            if (map[key] is { } v) return v.DeepClone();
        return schema[key]?.Default.DeepClone();
    }

    public bool Changed(string key)
    {
        if (InFile(key) is { } item) return Prefs(item).Get(item.Field!) is not null;
        lock (gate) return map.ContainsKey(key);
    }

    /// The setting when the schema puts it in a file of the add-on's own.
    private AddonSetting? InFile(string key) => schema[key] is { File: not null } item ? item : null;

    private AddonPrefs Prefs(AddonSetting item)
    {
        lock (gate)
        {
            if (!files.TryGetValue(item.File!, out var p))
                files[item.File!] = p = new AddonPrefs(Path.Combine(Path.GetDirectoryName(valuesFile)!, item.File!));
            return p;
        }
    }

    /// A list's entries (text only).
    public IReadOnlyList<string> List(string key) =>
        Get(key) is JsonArray a ? a.OfType<JsonValue>().Select(v => v.TryGetValue(out string? s) ? s : null).OfType<string>().ToList() : [];

    public void SetList(string key, IEnumerable<string> entries) => Set(key, new JsonArray(entries.Select(e => (JsonNode)JsonValue.Create(e)).ToArray()));

    /// A hotkey as Windows' modifier bits and virtual key (vk 0: none).
    public (uint mods, uint vk) Key(string key) =>
        Get(key) is JsonObject o ? ((uint)Math.Max(0, AddonSchema.Int(o["mods"]) ?? 0), (uint)Math.Max(0, AddonSchema.Int(o["vk"]) ?? 0)) : (0, 0);

    public void SetKey(string key, uint mods, uint vk) => Set(key, new JsonObject { ["mods"] = mods, ["vk"] = vk });

    /// A records setting's records: each id and its name (its label field; the id without one), in the file's order.
    public IReadOnlyList<(string id, string name)> Records(string key)
    {
        if (InFile(key) is not { Type: "records" } item || Get(key) is not JsonObject o) return [];
        return o.Where(p => p.Value is JsonObject).Select(p => (p.Key,
            item.Label is { } l && p.Value![l] is JsonValue v && v.TryGetValue(out string? n) && n.Length > 0 ? n : p.Key)).ToList();
    }

    /// A top-level field of the file the setting `key` lives in, one the add-on writes for Bloom to read; null when the
    /// setting is not in a file or the field is not there.
    public JsonNode? FileField(string key, string field) => InFile(key) is { } item ? Prefs(item).Get(field) : null;

    /// One field of a record, else that field's default.
    public JsonNode? Record(string key, string id, string field)
    {
        if (InFile(key) is not { } item) return null;
        return Prefs(item).Get(item.Field!, id, field) ?? item.Fields.FirstOrDefault(f => f.Key == field)?.Default.DeepClone();
    }

    public void SetRecord(string key, string id, string field, JsonNode value)
    {
        if (InFile(key) is { } item) Prefs(item).Set([item.Field!, id, field], value);
    }

    /// A switch: true/false, or a number (0 off, anything else on).
    public bool Bool(string key) => Get(key) switch
    {
        JsonValue v when v.GetValueKind() == JsonValueKind.True => true,
        JsonValue v when v.GetValueKind() == JsonValueKind.False => false,
        var n => AddonSchema.Int(n) is { } i && i != 0,
    };

    public int Int(string key) => AddonSchema.Int(Get(key)) ?? 0;

    /// Text, or a numbered choice's number as text.
    public string Text(string key) => Get(key) switch
    {
        JsonValue v when v.TryGetValue(out string? s) => s,
        var n when schema[key] is { Numeric: true } && AddonSchema.Int(n) is { } i => i.ToString(CultureInfo.InvariantCulture),
        _ => "",
    };

    /// A text setting's default (what an emptied field goes back to).
    public string Default(string key) => schema[key]?.Default is JsonValue v && v.TryGetValue(out string? s) ? s : "";

    public void Set(string key, bool value) => Set(key, JsonValue.Create(value));

    public void Set(string key, int value) => Set(key, JsonValue.Create(value));

    public void Set(string key, string value) => Set(key, JsonValue.Create(value));

    private void Set(string key, JsonNode value)
    {
        if (InFile(key) is { } own)
        {
            // a numbered choice is picked by its text
            if (own.Numeric && value is JsonValue t && t.TryGetValue(out string? digits) && int.TryParse(digits, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int n))
                value = JsonValue.Create(n);
            Prefs(own).Set([own.Field!], value);
            return;
        }
        lock (gate)
        {
            if (schema[key] is { } item && Same(item, value)) map.Remove(key);
            else map[key] = value;
            WriteSoon(key);
        }
    }

    /// Both files are written once the changes stop, values.json meanwhile too. Under `gate`.
    private void WriteSoon(string key)
    {
        changed.Add(key);
        if (pending is null)
        {
            var rest = WriteEvery - Stopwatch.GetElapsedTime(written);
            pending = new Timer(_ => Write(user: false), null, rest > Together ? rest : Together, Timeout.InfiniteTimeSpan);
        }
        settle ??= new Timer(_ => Flush(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        settle.Change(SaveAfter, Timeout.InfiniteTimeSpan);
    }

    /// Each of `keys` as it is set now (null: not set, so its default), for Restore.
    public IReadOnlyDictionary<string, JsonNode?> Save(IEnumerable<string> keys) => keys.Distinct().ToDictionary(k => k, Raw);

    /// Puts saved values back; false when they all were as they are.
    public bool Restore(IReadOnlyDictionary<string, JsonNode?> saved)
    {
        bool any = false;
        foreach (var (key, value) in saved)
        {
            if (JsonNode.DeepEquals(Raw(key), value)) continue;
            any = true;
            if (InFile(key) is { } own)
            {
                Prefs(own).Set([own.Field!], value ?? own.Default);
                continue;
            }
            lock (gate)
            {
                if (value is null) map.Remove(key);
                else map[key] = value.DeepClone();
                WriteSoon(key);
            }
        }
        return any;
    }

    private JsonNode? Raw(string key)
    {
        if (InFile(key) is { } own) return Prefs(own).Get(own.Field!);
        lock (gate) return map[key]?.DeepClone();
    }

    /// A value equal to the default (a switch's 0/1 against true/false too).
    private static bool Same(AddonSetting item, JsonNode value) => item.Type switch
    {
        "bool" => (item.Default.GetValueKind() == JsonValueKind.True) == (value.GetValueKind() == JsonValueKind.True || AddonSchema.Int(value) is { } i && i != 0),
        "int" => AddonSchema.Int(item.Default) == AddonSchema.Int(value),
        _ => JsonNode.DeepEquals(item.Default, value),
    };

    /// What is waiting goes to both files now. It runs from the timers, a theme change's worker and the UI at once: one
    /// write at a time takes the values and writes them, so an older snapshot never lands after a newer one.
    public void Flush() => Write(user: true);

    /// `user`: the user's file too, waited on until it is on the disk (values.json is made again from it at each start);
    /// else values.json alone, while a run of changes goes on.
    private void Write(bool user)
    {
        lock (writeGate)
        {
            AddonPrefs[] own;
            lock (gate) own = files.Values.ToArray();
            foreach (var p in own) p.Flush();
            lock (gate)
            {
                if (changed.Count == 0 || !user && unread) return;
                // A launch choice must never reach the live file as a slider preview.
                if (!user && taskbarChanged is not null && TaskbarRoute != published) user = true;
            }
            // Re-read at the end of the run, not at slider frequency. The file may have become readable or
            // been changed elsewhere. Overlay only keys changed here, including resets to their default.
            var read = user ? Read(userFile, retry: unread) : null;
            string text;
            string[] saving = [];
            var route = published;
            lock (gate)
            {
                pending?.Dispose();
                pending = null;
                written = Stopwatch.GetTimestamp();
                if (user)
                {
                    settle?.Dispose();
                    settle = null;
                    unread = read is null;
                    if (read is null)
                    {
                        Retry();
                        return;
                    }
                    Merge(read);
                    saving = changed.ToArray();
                    changed.Clear();
                }
                if (taskbarChanged is not null)
                {
                    route = TaskbarRoute;
                    if (!user && route != published) return; // changed since the first lock; the settle timer will flush
                }
                text = AddonHub.ValuesText(map);
            }
            foreach (string file in user ? new[] { userFile, valuesFile } : new[] { valuesFile })
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                    if (File.Exists(file) && File.ReadAllText(file) == text) continue;
                    if (file == userFile) AtomicFile.WriteText(file, text, durable: true);
                    else
                        AtomicFile.Write(file, stream =>
                        {
                            using var w = new StreamWriter(stream);
                            w.Write(text);
                        });
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    Log.Error("add-on values " + Path.GetFileName(file), e);
                    StoreIssue.Report(file, writing: true);
                    if (user)
                        lock (gate)
                        {
                            changed.UnionWith(saving);
                            Retry();
                        }
                    if (taskbarChanged is not null) return;
                }
            if (user && taskbarChanged is not null && published != route)
            {
                published = route;
                taskbarChanged(this);
            }
        }
    }

    private void Retry() =>
        settle ??= new Timer(_ => Flush(), null, TimeSpan.FromSeconds(5), Timeout.InfiniteTimeSpan);
}
