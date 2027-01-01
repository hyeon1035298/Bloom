using System;
using System.Collections.Generic;
using Bloom.App;
using Bloom.Core;

namespace Bloom.Ui;

/// Every settings line as text, for the launcher's root search ("유리 효과" finds 설정 › 테마). The lines come from the
/// settings pages themselves (SettingsView in collect mode), so no second list of titles exists. Built on the UI thread
/// at the first search that needs it and kept until a save changes what the pages read (Settings.CatalogFingerprint; the
/// home's split or the volume doesn't): some lines show only for some settings (번역 생각 수준 not for Haiku), and the
/// language is fixed for a run. What the lines say about the state of the PC (a count, a path) is that of the last build.
internal static class SettingsCatalog
{
    /// One line of the settings window: its title, what is said of it there (on the page or with the pointer on it), the
    /// group and the page it is in.
    internal sealed record Line(string Title, string Sub, string Group, string PageKey, string PageTitle)
    {
        /// Matched the way the settings window's filter does: the title first, the rest as aliases.
        public MatchTarget Match => match ??= FoundSettings.Target(Title, Sub, Group, PageTitle, Also, Names);
        private MatchTarget? match;

        /// More words it is found by: the short ones its page has under its name, and its tooltip's.
        public string? Also { get; init; }

        /// What it can be set to, and the everyday words for it (SettingsWords): each found from its own beginning.
        public IReadOnlyList<string> Names { get; init; } = [];

        /// The switch to turn on before it does anything, in words, while its page does not show it; null: nothing.
        public string? Needs { get; init; }

        /// What it was set to when it was collected, in words (SettingsView.Values.cs); null: not one value to say.
        public string? Value { get; init; }

        /// Its page and, when it stands in one, its group: two lines of one name (메모, a home block and the data to clear)
        /// are told apart by it.
        public string Where => Group.Length > 0 && Group != PageTitle ? $"{PageTitle} › {Group}" : PageTitle;
    }

    /// `line` as its page has it now. The kept lines do for a search, but not for what they are set to: an add-on's
    /// settings change in a file of their own, which the cache does not follow. Its page alone is read: this runs for every
    /// setting the selection rests on.
    public static Line Now(Host host, Line line) =>
        new SettingsView(host, collectOnly: true).Collect(line.PageKey).Find(l => l.PageKey == line.PageKey && l.Group == line.Group && l.Title == line.Title) ?? line;

    private static (int version, byte[] print, List<Line> lines)? cache;

    public static IReadOnlyList<Line> All(Host host)
    {
        int version = Settings.Version;
        if (cache is { } c && c.version == version) return c.lines;
        byte[] print = Settings.CatalogFingerprint();
        // saved, but nothing the pages read moved: the lines stand
        if (cache is { } had && had.print.AsSpan().SequenceEqual(print))
        {
            cache = (version, print, had.lines);
            return had.lines;
        }
        var lines = new SettingsView(host, collectOnly: true).Collect();
        cache = (version, print, lines);
        return lines;
    }
}
