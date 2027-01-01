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
        var found = FoundSettings.Sorted(q, Certain(), f => (f.Place, f.Line.PageKey, f.Line.PageTitle)).Select(f => f.Line)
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

        // among everything else the launcher finds, only lines that have all that was typed, the best match first
        IEnumerable<(SettingsCatalog.Line Line, FoundSettings.Place Place)> Certain()
        {
            var lines = new List<(SettingsCatalog.Line Line, FoundSettings.Place Place, int Score)>();
            foreach (var line in SettingsCatalog.All(host))
            {
                if (FoundSettings.Find(q, line.Match, line.Sub) is not { } place || place == FoundSettings.Place.Partly) continue;
                int score = Matcher.Score(q, line.Match);
                if (place < FoundSettings.Place.Inside || score >= Matcher.AsTyped) lines.Add((line, place, score));
            }
            return lines.OrderByDescending(l => l.Score).Select(l => (l.Line, l.Place));
        }

        bool AlreadyShown(string title)
        {
            foreach (var section in results)
                foreach (var item in section.Items)
                    if (item.Title == title) return true;
            return false;
        }
    }
}
