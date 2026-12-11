using System;
using System.Collections.Generic;
using Bloom.Search;

namespace Bloom.Core;

/// 검색 결과 순서: the order of the launcher's sections (칸) for a typed line, set in 설정 › 런처. Six of them move: 결과
/// (apps, commands, Windows settings, folders, site shortcuts and custom commands ranked together), 메모, 열린 창, 북마크,
/// Bloom 설정 and 파일 (Everything's files, or the recent files while Everything is not running: one key). What answers
/// the typed line itself (a calculation, a date, a timer, a colour, "메모 …") stays above them and 다른 곳에서 찾기 below
/// (App\Engine\Engine.Root.cs). Only the order is set here: each section is switched on and off where it always was.
internal static class ResultOrder
{
    public const string Results = "results", Notes = "notes", Windows = "windows", Bookmarks = "bookmarks", BloomSettings = "settings", Files = "files";

    /// A section that answers the line only as a word may (a colour word, Engine.ColorWords): its key is in no order, so
    /// it ranks after every key there and goes below the results and the files, late ones too (InsertAt).
    public const string Loose = "loose";

    /// Every key in the default order: the results first, the files last.
    public static readonly IReadOnlyList<string> Default = [Results, Notes, Windows, Bookmarks, BloomSettings, Files];

    /// The group of 설정 › 런처 that sets the order, and the one name its lines are found by.
    public static string GroupTitle => Tr("검색 결과 순서", "Search Result Order");

    /// Whether a filter of 설정 finds the group's lines: by the group's name only, never by a section's own name ("파일",
    /// "북마크": those find the settings that switch them). Matched from its start or a word's start, or anywhere from two
    /// letters on, as the launcher's settings search starts at two: one letter inside a word is chance ("색" is in 검색).
    public static bool FoundBy(string filter)
    {
        var q = new Query(filter);
        int score = Matcher.Score(q, new MatchTarget(GroupTitle));
        return score >= Matcher.AtStart || score > 0 && q.Compact.Length >= 2;
    }

    /// A section's name as the list shows it and what it holds (설정's line).
    public static (string name, string about) Describe(string key) => key switch
    {
        Results => (Tr("결과", "Results"), Tr("앱, 명령, Windows 설정, 폴더, 사이트 바로 가기, 사용자 명령 중 잘 맞는 9개", "Top 9 matches from apps, commands, Windows settings, folders, site shortcuts and custom commands")),
        Notes => (Tr("메모", "Notes"), Tr("내용이 일치하는 메모 3개까지", "Up to 3 notes with matching text")),
        Windows => (Tr("열린 창", "Open Windows"), Tr("제목이 일치하는 열린 창 3개까지", "Up to 3 open windows with matching titles")),
        Bookmarks => (Tr("북마크", "Bookmarks"), Tr("브라우저 북마크 5개까지", "Up to 5 browser bookmarks")),
        BloomSettings => (Tr("Bloom 설정", "Bloom Settings"), Tr("이름이 일치하는 설정 3개까지", "Up to 3 matching settings")),
        Files => (Tr("파일", "File"), Tr("Everything에서 5개까지, 꺼져 있으면 최근 파일에서 찾음", "Up to 5 from Everything, or recent files when it's not running")),
        _ => (key, ""),
    };

    /// A stored order made whole: unknown keys and repeats go, and a key it lacks (one added after it was saved) joins
    /// right after the key before it in the default order. Null or empty: the default order.
    public static List<string> Normalize(IEnumerable<string?>? stored)
    {
        var list = new List<string>(Default.Count);
        foreach (string? key in stored ?? [])
            if (key is not null && IndexOf(Default, key) >= 0 && !list.Contains(key)) list.Add(key);
        for (int i = 0; i < Default.Count; i++)
        {
            if (list.Contains(Default[i])) continue;
            list.Insert(i == 0 ? 0 : list.IndexOf(Default[i - 1]) + 1, Default[i]); // the one before it is in by now
        }
        return list;
    }

    /// The order in use: the stored one made whole, the default when none is stored.
    public static List<string> Current() => Normalize(Settings.Current.ResultOrder);

    /// The sections that carry a key (Section.OrderKey) put in `order`, in the places those sections take now; one with
    /// no key (what answers the typed line, 다른 곳에서 찾기) keeps its place.
    public static void Arrange(List<Section> sections, IReadOnlyList<string> order)
    {
        var slots = new List<int>();
        for (int i = 0; i < sections.Count; i++)
            if (sections[i].OrderKey is not null) slots.Add(i);
        if (slots.Count < 2) return;
        var keyed = slots.ConvertAll(i => sections[i]);
        keyed.Sort((a, b) => Rank(a, order).CompareTo(Rank(b, order))); // no two sections share a key
        for (int n = 0; n < slots.Count; n++) sections[slots[n]] = keyed[n];
    }

    /// Where a section that comes late (the files, once Everything answers) goes in a list already arranged: before the
    /// first keyed section that follows it in `order`, else after the last keyed one, else before 다른 곳에서 찾기 (or
    /// at the end).
    public static int InsertAt(List<Section> sections, string key, IReadOnlyList<string> order)
    {
        int rank = Rank(key, order), last = -1;
        for (int i = 0; i < sections.Count; i++)
        {
            if (sections[i].OrderKey is null) continue;
            if (Rank(sections[i], order) > rank) return i;
            last = i;
        }
        if (last >= 0) return last + 1;
        int fallback = sections.FindIndex(s => s.Fallback);
        return fallback >= 0 ? fallback : sections.Count;
    }

    /// 설정: dragged, the key goes before what was at `before` (Count: at the end).
    public static void MoveTo(string key, int before)
    {
        var list = Current();
        int i = list.IndexOf(key);
        if (i < 0) return;
        list.RemoveAt(i);
        list.Insert(Math.Clamp(before > i ? before - 1 : before, 0, list.Count), key);
        Save(list);
    }

    /// 설정's ▲ ▼ and Ctrl+↑↓: one place up (-1) or down (+1).
    public static void Move(string key, int d)
    {
        var list = Current();
        int i = list.IndexOf(key), j = i + d;
        if (i < 0 || j < 0 || j >= list.Count) return;
        (list[i], list[j]) = (list[j], list[i]);
        Save(list);
    }

    /// The default order is kept as none stored, so a later default reaches whoever never changed it.
    private static void Save(List<string> list)
    {
        Settings.Current.ResultOrder = Same(list, Default) ? null : list;
        Settings.Save();
    }

    private static bool Same(List<string> a, IReadOnlyList<string> b)
    {
        if (a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++)
            if (a[i] != b[i]) return false;
        return true;
    }

    private static int Rank(Section s, IReadOnlyList<string> order) => Rank(s.OrderKey!, order);

    private static int Rank(string key, IReadOnlyList<string> order) => IndexOf(order, key) is >= 0 and var i ? i : order.Count;

    private static int IndexOf(IReadOnlyList<string> list, string key)
    {
        for (int i = 0; i < list.Count; i++)
            if (list[i] == key) return i;
        return -1;
    }
}
