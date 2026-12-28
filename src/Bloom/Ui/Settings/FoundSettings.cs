using System;
using System.Collections.Generic;
using System.Linq;
using Bloom.Core;

namespace Bloom.Ui;

/// How the settings window's filter and the launcher's search find settings lines, and in what order they list them.
internal static class FoundSettings
{
    /// Where a line has a word that begins with what was typed, best first; Inside: only somewhere in a word, or loosely.
    public enum Place
    {
        Title,
        Under,
        Elsewhere,
        Inside,
    }

    /// What a line is found by: its title, the line under it, its group and page, and words it has in its tooltip only.
    public static MatchTarget Target(string title, string? sub, string group, string page, string? also) => new(title, [sub ?? "", group, page, also ?? ""]);

    /// `line` as Target made it, `sub` the line under its title there; null: not found.
    public static Place? Find(Query q, MatchTarget line, string? sub)
    {
        if (Matcher.Score(q, line) <= 0) return null;
        if (Matcher.Begins(q, line)) return Place.Title;
        if (line.Aliases is not { } rest) return Place.Inside;
        if (!string.IsNullOrWhiteSpace(sub) && Matcher.Begins(q, rest[0])) return Place.Under;
        return rest.Any(a => Matcher.Begins(q, a)) ? Place.Elsewhere : Place.Inside;
    }

    /// The found lines in their order: by where the word was found, as they came in within that. The page called by what was
    /// typed comes before the others, the add-ons' own pages with 애드온 ("단축키" → 단축키's own lines, not those that
    /// mention a shortcut).
    public static List<T> Sorted<T>(Query q, IEnumerable<T> found, Func<T, (Place Place, string PageKey, string PageTitle)> of)
    {
        var all = found.Select(line => (line, at: of(line))).ToList();
        string? called = all.Where(f => TopPage(f.at.PageKey) == f.at.PageKey).Select(f => (f.at.PageKey, f.at.PageTitle)).Distinct()
            .Select(p => (p.PageKey, score: Matcher.Score(q, new MatchTarget(p.PageTitle))))
            .Where(p => p.score >= Matcher.AtStart).OrderByDescending(p => p.score).FirstOrDefault().PageKey;
        return [.. all.OrderBy(f => TopPage(f.at.PageKey) == called ? 0 : 1).ThenBy(f => f.at.Place).Select(f => f.line)];
    }

    /// `lines` (Sorted) as the filter shows them, and the ones it folds away: those one letter finds only inside other words,
    /// as long as it finds something else too ("색" is in 검색).
    public static (List<T> Shown, List<T> Folded) Parted<T>(Query q, List<T> lines, Func<T, Place> of)
    {
        if (!q.OneLetter || lines.TrueForAll(l => of(l) == Place.Inside)) return (lines, []);
        return (lines.FindAll(l => of(l) != Place.Inside), lines.FindAll(l => of(l) == Place.Inside));
    }

    /// The category a page is in: its own, or the one it is listed under.
    private static string TopPage(string page) => page.StartsWith(SettingsView.AddonPageKey(""), StringComparison.Ordinal) ? "addons" : page;
}
