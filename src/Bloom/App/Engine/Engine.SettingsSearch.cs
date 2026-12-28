using System.Collections.Generic;
using System.Linq;
using Bloom.Core;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.App;

/// Bloom's own settings in the root search: "유리 효과", "단축키", "glass" list the matching lines of 설정, and Enter opens
/// the settings window on that line. The lines are the settings pages' own (SettingsCatalog).
internal sealed partial class Engine
{
    /// At most this many settings lines in the root search.
    private const int SettingsRows = 2;

    /// A single letter would match a line of almost any text, so the search starts at two.
    private const int SettingsMinChars = 2;

    private Section? RootSettings(Query q, List<Section> results)
    {
        if (q.Lower.Length < SettingsMinChars) return null;
        // Match against the ranked results before display order can move the settings above them.
        var found = FoundSettings.Sorted(q, Score(SettingsCatalog.All(host), l => l.Match, q), l => (FoundSettings.Find(q, l.Match, l.Sub) ?? FoundSettings.Place.Inside, l.PageKey, l.PageTitle))
            .Where(l => !AlreadyShown(l.Title)).DistinctBy(l => l.Title).Take(SettingsRows).ToList();
        if (found.Count == 0) return null;
        var s = new Section(Tr("Bloom 설정", "Bloom Settings")) { OrderKey = ResultOrder.BloomSettings };
        foreach (var line in found)
            s.Items.Add(new ResultItem
            {
                Id = $"cfg:{line.PageKey}:{line.Title}",
                Kind = ItemKind.Setting,
                Title = line.Title,
                Subtitle = line.Needs is { } needs ? $"{line.Where}, {needs}" : line.Where,
                Accessory = Tr("설정", "Settings"),
                Icon = IconSpec.Of(G.Settings),
                Data = line,
                Run = () => host.OpenSettings(line.PageKey, line.Title),
            });
        return s;

        bool AlreadyShown(string title)
        {
            foreach (var section in results)
                foreach (var item in section.Items)
                    if (item.Title == title) return true;
            return false;
        }
    }
}
