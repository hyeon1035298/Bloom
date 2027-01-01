using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using Bloom.Core;

namespace Bloom.Ai;

/// Conversations back from one of Bloom's own copies (AutoBackup).
internal sealed partial class Chats
{
    /// Count the conversations brought back and the chat files that could not be read. A conversation still here
    /// stays as it is and isn't a read failure. Attached files are in no copy: a message shows their names.
    public (int Restored, int Skipped) BringBack(string copy)
    {
        using var zip = ZipFile.OpenRead(copy);
        var (files, groups) = SettingsTransfer.ReadChats(zip);
        // A file can have only one owner, even if the archive lists it twice.
        var ids = Threads.Select(t => t.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        // A conversation may be absent from the list after a failed deletion or a failed read at startup.
        // Only restore deleted files, never replace the newer text still on disk.
        var back = new List<ChatThread>();
        int skipped = 0;
        foreach (var file in files)
        {
            string name = file.Name;
            if (!name.EndsWith(".json", StringComparison.Ordinal) || name.Length == 5) { skipped++; continue; }
            string id = name[..^5];
            if (id.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || id.TrimEnd(' ', '.').Length != id.Length) { skipped++; continue; }
            if (ids.Contains(id) || File.Exists(Path.Combine(dir, name))) continue;
            if (Parse<ChatThread>(file) is not { Messages.Count: > 0 } t || t.Id != id) { skipped++; continue; }
            ids.Add(id);
            back.Add(t);
        }
        if (back.Count == 0) return (0, skipped);
        if (Parse<List<ChatGroup>>(groups) is { } were)
        {
            // Root lists can contain null entries. Pick the usable groups before changing the live list.
            var needed = back.Select(t => t.Group).OfType<string>().ToHashSet();
            needed.ExceptWith(Groups.Select(g => g.Id));
            Groups.AddRange(were.OfType<ChatGroup>().Where(g => g.Id.Length > 0 && needed.Remove(g.Id)).ToList());
        }
        else if (groups is not null) skipped++;
        foreach (var t in back)
        {
            if (GroupOf(t) is null) t.Group = null;
            if (t.SessionProvider != "t3") t.ForgetSession(); // what a CLI kept of it may have gone with it; T3 keeps its own threads
            Threads.Add(t);
            Save(t);
        }
        Threads.Sort((a, b) => b.Updated.CompareTo(a.Updated));
        SaveGroups();
        return (back.Count, skipped);
    }

    private static T? Parse<T>(ZipArchiveEntry? file) where T : class
    {
        if (file is null) return null;
        try
        {
            using var from = file.Open();
            using var to = new MemoryStream();
            from.CopyTo(to);
            return Json.Deserialize<T>(to.ToArray(), Json.StoreOptions);
        }
        catch (JsonException e)
        {
            Log.Error("left out of the restore: " + file.Name, e);
            return null;
        }
    }
}
