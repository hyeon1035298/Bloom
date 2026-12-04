using System;
using System.Collections.Generic;
using Bloom.App;
using Bloom.Core;

namespace Bloom.Ui;

/// Every settings line as text, for the launcher's root search ("유리 효과" finds 설정 › 성능). The lines come from the
/// settings pages themselves (SettingsView in collect mode), so no second list of titles exists. Built on the UI thread
/// at the first search that needs it and kept until a save changes what the pages read (Settings.CatalogFingerprint; the
/// home's split or the volume doesn't): some lines show only for some settings (번역 생각 수준 not for Haiku), and the
/// language is fixed for a run. What the lines say about the state of the PC (a count, a path) is that of the last build.
internal static class SettingsCatalog
{
    /// One line as the settings window shows it: its title and the line under it, the group and the page it is in.
    internal sealed record Line(string Title, string Sub, string Group, string PageKey, string PageTitle)
    {
        /// Matched the way the settings window's filter does: the title first, the rest as aliases.
        public MatchTarget Match { get; } = new(Title, new[] { Sub, Group, PageTitle });
    }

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
