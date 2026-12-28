using System.Collections.Generic;
using System.Linq;
using Bloom.Core;
using Bloom.Music;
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
        ("settings.json", ReloadSettings, Settings.Flush, true),
        (HomeBook.File, HomeBook.Reload, HomeBook.Flush, true),
        ("usage.json", Usage.Load, Usage.Flush, true),
        ("learned.json", QueryMemory.Load, QueryMemory.Flush, true),
        ("favorites.json", Favorites.Load, Favorites.Flush, true),
        ("names.json", AppNames.Load, AppNames.Flush, true),
        ("hidden.json", HiddenResults.Load, HiddenResults.Flush, true),
        ("quicklinks.json", Quicklinks.Load, Quicklinks.Flush, true),
        ("usercommands.json", UserCommands.Load, UserCommands.Flush, true),
        ("rates.json", Rates.Load, null, false), // a cache in the local folder, written when the rates are fetched
        ("notices.json", null, NoticeLog.Flush, false), // read the first time it is asked for
        ("timers.json", Timers.Load, Timers.Flush, true),
        ("notes.json", Notes.Load, Notes.Flush, true),
        ("colors.json", ColorBook.Load, ColorBook.Flush, true),
    ];

    /// What the start reads once the settings are in.
    public static IEnumerable<Store> AfterSettings => All.Skip(1);

    /// What a settings file brings, the settings first.
    public static IEnumerable<Store> Travelling => All.Where(s => s.Travels);

    // Import and restore replace the settings without going through the player's controls.
    private static void ReloadSettings()
    {
        var before = Settings.Current;
        Settings.Load();
        var now = Settings.Current;
        if (PlayerWays.Of(before.PlayerMode) != MusicPlayer.Way ||
            MusicPlayer.Way == PlayerWays.Jriver && (before.JriverAddress != now.JriverAddress || before.JriverUser != now.JriverUser))
            MusicPlayer.ModeChanged(pollWhenHidden: false);
    }
}
