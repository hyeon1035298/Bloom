using System;
using System.Collections.Generic;
using System.Linq;
using Bloom.App;

namespace Bloom.Core;

/// One global shortcut the user gave to one item (Ctrl+K › 단축키 지정): the combo and the item, kept as a favorite
/// entry so it runs the same way a pinned one does (an app, a folder, a file, a site, a command, a window layout …).
internal sealed class ItemKey
{
    public string Combo { get; set; } = ""; // "ctrl+alt+m" (App\Hotkeys.cs Parse)
    public Favorites.Entry Item { get; set; } = new();
}

/// The shortcuts given to single items, in Settings.ItemKeys (they move with 설정 내보내기). Registered by Host next to
/// Bloom's own shortcuts, which win a clash.
internal static class ItemKeys
{
    public static IReadOnlyList<ItemKey> All => Settings.Current.ItemKeys;

    public static string? For(string id) => Settings.Current.ItemKeys.Find(k => k.Item.Id == id)?.Combo;

    /// By their items' names, those whose name or keys hold the typed `line`; nothing typed: all of them.
    public static List<ItemKey> Matching(string line)
    {
        string q = line.Trim();
        return [.. All
            .Where(k => q.Length == 0 || k.Item.Title.Contains(q, StringComparison.CurrentCultureIgnoreCase) || Hotkeys.Label(k.Combo).Contains(q, StringComparison.OrdinalIgnoreCase))
            .OrderBy(k => k.Item.Title, StringComparer.CurrentCultureIgnoreCase)];
    }

    /// Those given to an old id of `moved` go on under its new one, where that has none yet; whether any did, which are
    /// then to be registered again.
    public static bool Rekey(IReadOnlyDictionary<string, string> moved)
    {
        var old = Settings.Current.ItemKeys.FindAll(k => moved.TryGetValue(k.Item.Id, out string? to) && For(to) is null);
        foreach (var k in old) k.Item.Id = moved[k.Item.Id];
        if (old.Count > 0) Settings.Save();
        return old.Count > 0;
    }

    /// `combo` null or empty takes the shortcut off.
    public static void Set(Favorites.Entry item, string? combo)
    {
        var list = Settings.Current.ItemKeys;
        list.RemoveAll(k => k.Item.Id == item.Id);
        if (!string.IsNullOrEmpty(combo))
            list.Add(new ItemKey
            {
                Combo = combo,
                Item = new Favorites.Entry { Id = item.Id, Kind = item.Kind, Title = item.Title, Subtitle = item.Subtitle, Target = item.Target },
            });
        Settings.Save();
    }
}
