using System;
using System.Collections.Generic;
using System.Linq;
using Bloom.Core;

namespace Bloom.Ui;

/// How the settings window's filter and the launcher's search find settings lines, and in what order they list them.
internal static class FoundSettings
{
    /// Where a line has a word that begins with what was typed, best first; Inside: only somewhere in a word, or loosely;
    /// Partly: several words of which it has only a part, listed only where nothing else is found.
    public enum Place
    {
        Title,
        Under,
        Elsewhere,
        Inside,
        Partly,
    }

    /// What people type along with the thing they look for ("검색 순서 바꾸기"): a line without it is found as well, after
    /// the lines that have every word.
    private static readonly HashSet<string> Doing =
    [
        "바꾸기", "바꾸는", "변경", "변경하기", "설정", "설정하기", "하기", "하는", "고르기", "선택", "조절", "조정", "방법", "법", "끄기", "켜기", "숨기기", "없애기",
        "지우기", "삭제", "추가", "넣기", "빼기", "보기", "표시", "가져오기",
        "change", "set", "settings", "choose", "adjust", "turn", "on", "off", "hide", "show", "remove", "delete", "add", "import", "how", "to",
    ];

    /// What a line is found by: its title, what is said of it (`sub`), its group and page, `also`, more words of its own, and
    /// `names`, each found from its own beginning: the values to pick from and the everyday words for it (SettingsWords).
    public static MatchTarget Target(string title, string? sub, string group, string page, string? also, IEnumerable<string>? names = null) =>
        new(title, [sub ?? "", group, page, also ?? "", .. names ?? []]);

    /// `line` as Target made it, `sub` what is said of it there; null: not found. What was typed is looked for as it stands,
    /// then word by word: "작업표시줄 간격" is a line whose page has the one word and whose name has the other.
    public static Place? Find(Query q, MatchTarget line, string? sub)
    {
        var whole = Whole(q, line, sub);
        if (q.Parts.Count == 0 || whole <= Place.Under) return whole;
        if (whole == Place.Inside && Matcher.Score(q, line) < Matcher.AsTyped) whole = Place.Partly;
        return ByWords(q, line) is { } words && !(whole < words) ? words : whole;
    }

    /// The place of a line that has every word typed: Title where each begins a word of its name. Partly: it lacks one of Doing.
    private static Place? ByWords(Query q, MatchTarget line)
    {
        bool every = true, looked = false, allNamed = true, named = false;
        foreach (var word in q.Parts)
        {
            bool has = Matcher.Score(word, line) >= (word.OneLetter ? Matcher.AtStart : Matcher.AsTyped);
            if (Doing.Contains(word.Lower))
            {
                every &= has;
                continue;
            }
            if (!has) return null;
            looked = true;
            bool here = Matcher.Begins(word, line);
            allNamed &= here;
            named |= here;
        }
        if (!looked) return null;
        return !every ? Place.Partly : allNamed ? Place.Title : named ? Place.Under : Place.Elsewhere;
    }

    private static Place? Whole(Query q, MatchTarget line, string? sub)
    {
        if (Matcher.Score(q, line) <= 0) return null;
        if (Matcher.Begins(q, line)) return Place.Title;
        if (line.Aliases is not { } rest) return Place.Inside;
        if (q.OneLetter && rest.Any(a => a.Lower == q.Lower)) return Place.Title; // one letter that is a whole name of it is meant ("색" for 강조색)
        if (!string.IsNullOrWhiteSpace(sub) && Matcher.Begins(q, rest[0])) return Place.Under;
        return rest.Any(a => Matcher.Begins(q, a)) ? Place.Elsewhere : Place.Inside;
    }

    /// The found lines in their order: by where the word was found, as they came in within that. The page called by what was
    /// typed comes before the others, the add-ons' own pages with 애드온 ("단축키" → 단축키's own lines, not those that
    /// mention a shortcut). Those found Partly are left out where there are others.
    public static List<T> Sorted<T>(Query q, IEnumerable<T> found, Func<T, (Place Place, string PageKey, string PageTitle)> of)
    {
        var all = found.Select(line => (line, at: of(line))).ToList();
        if (all.Exists(f => f.at.Place != Place.Partly)) all.RemoveAll(f => f.at.Place == Place.Partly);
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
