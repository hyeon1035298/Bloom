using System.Collections.Generic;
using System.Linq;
using Bloom.Core;
using Bloom.Search;
using Store = (string File, System.Action? Load, System.Action? Flush, bool Travels);

namespace Bloom.App;

/// The stores Bloom reads from its data folders at the start and writes at a quit, one row each, in the order they are
/// read and written. `Travels`: in a settings file (SettingsTransfer.Files), so read again after an import. The settings
/// come first: the start reads them before the rest (and before the add-ons it may start), a reload and a save do too.
internal static class DataStores
{
    public static readonly IReadOnlyList<Store> All =
    [
        ("settings.json", Settings.Load, Settings.Flush, true),
        ("usage.json", Usage.Load, Usage.Flush, false),
        ("learned.json", QueryMemory.Load, QueryMemory.Flush, false),
        ("favorites.json", Favorites.Load, Favorites.Flush, true),
        ("names.json", AppNames.Load, AppNames.Flush, true),
        ("hidden.json", HiddenResults.Load, HiddenResults.Flush, true),
        ("quicklinks.json", Quicklinks.Load, Quicklinks.Flush, true),
        ("usercommands.json", UserCommands.Load, UserCommands.Flush, true),
        ("rates.json", Rates.Load, null, false), // a cache in the local folder, written when the rates are fetched
        ("notices.json", null, NoticeLog.Flush, false), // read the first time it is asked for
        ("timers.json", Timers.Load, Timers.Flush, false),
        ("notes.json", Notes.Load, Notes.Flush, false),
        ("colors.json", ColorBook.Load, ColorBook.Flush, true),
    ];

    /// What the start reads once the settings are in.
    public static IEnumerable<Store> AfterSettings => All.Skip(1);

    /// What a settings file brings, the settings first.
    public static IEnumerable<Store> Travelling => All.Where(s => s.Travels);
}
