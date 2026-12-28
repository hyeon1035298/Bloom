using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace Bloom.Core;

/// How the notes and timers of a settings file come in: they join the ones here, and none of those goes.
internal static class ImportJoin
{
    /// `here` with the notes of `incoming` → notes.json as it is after it, and how many came in. Of two with one id the
    /// one changed later stays; `restore`: the incoming one, whichever is newer.
    public static (string Json, int Came) Notes(string? here, string incoming, bool restore)
    {
        var all = Read<Notes>(here);
        int came = Join(all, incoming, restore);
        return (Json.Serialize(all), came);
    }

    /// Use the very same join for the preview. Replaced entries keep their position and new ones
    /// follow the local list. A second occurrence of the same id is not a second note.
    internal static NoteRestore CompareNotes(string? here, string incoming)
    {
        var all = Read<Notes>(here);
        var before = all.Items.ToArray();
        Join(all, incoming, restore: true);
        return new NoteRestore(here, before, all);
    }

    private static int Join(Notes all, string incoming, bool restore)
    {
        var positions = new Dictionary<string, int>();
        for (int i = 0; i < all.Items.Count; i++) positions.TryAdd(all.Items[i].Id, i);
        int came = 0;
        var items = Read<Notes>(incoming).Items;
        // A restore uses the last copy of each id. Compare it once against the actual local
        // note, not an intermediate copy which can make an unchanged note lose its timestamp.
        foreach (var note in restore ? items.GroupBy(n => n.Id).Select(group => group.Last()) : items)
        {
            if (!positions.TryGetValue(note.Id, out int at))
            {
                positions.Add(note.Id, all.Items.Count);
                all.Items.Add(note);
            }
            else if (restore ? Same(all.Items[at], note) : note.Updated <= all.Items[at].Updated) continue;
            else all.Items[at] = note;
            came++;
        }
        return came;
    }

    /// `here` with the timers of `incoming` that are not over at `now` (unix ms), which a paused one never is; one waiting
    /// here stays as it is. A missed repeat still has work to do: it rings once on load.
    public static string Timers(string? here, string incoming, long now)
    {
        var all = Read<Timers>(here);
        all.Items.AddRange(Read<Timers>(incoming).Items.Where(t => t.PausedLeft is not null || t.Repeat is not null || t.Due > now).ExceptBy(all.Items.Select(t => t.Id).ToList(), t => t.Id));
        return Json.Serialize(all);
    }

    private static bool Same(Note a, Note b) => a.Text == b.Text && a.Pinned == b.Pinned;

    private static T Read<T>(string? json) where T : new() =>
        json is null ? new T() : JsonSerializer.Deserialize<T>(json, Json.StoreOptions) ?? throw new JsonException("empty store");
}
