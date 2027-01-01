using System;
using System.Collections.Generic;
using System.Linq;
using Bloom.Core;

namespace Bloom.Search;

/// A group of the emoji view: its header, the shorter name it has among the groups over the grid (null: the title).
internal sealed record SymbolGroup(string Title, string? Tab, List<SymbolEntry> Entries);

/// The groups of the emoji view. The starter list (tools\make_symbols.py) is written theme after theme, so a theme is
/// all from its first emoji up to the next theme's; the emoji known by their English name alone and the text symbols
/// come last.
internal static class SymbolGroups
{
    /// How many the first group shows: two lines of the grid at the launcher's own width.
    private const int FrequentCount = 24;

    /// What fills the first group until as many were pasted: the starter list's first faces, then these.
    private const int StarterFaces = 16;

    private static readonly string[] Starters = ["👍", "🙏", "👏", "🎉", "🔥", "✨", "❤️", "☕"];

    /// The themes in the order they are shown, each with the emoji it starts at in the starter list.
    internal static readonly (string Title, string First)[] Themes =
    [
        (Tr("표정", "Faces"), "😀"),
        (Tr("사람과 손", "People and hands"), "👋"),
        (Tr("동물과 자연", "Animals and nature"), "🐶"),
        (Tr("음식", "Food"), "🍎"),
        (Tr("활동", "Activities"), "🎉"),
        (Tr("여행과 장소", "Travel and places"), "🏠"),
        (Tr("물건", "Objects"), "📷"),
        (Tr("기호", "Symbols"), "✅"),
    ];

    /// Every emoji and symbol once: those pasted last and the common ones, then the rest by theme.
    public static List<SymbolGroup> All()
    {
        var first = Pasted().Concat(Symbols.All.Where(e => e.Emoji && e.Rank is > 0 and <= StarterFaces)).Concat(Starters.Select(Symbols.Of).OfType<SymbolEntry>())
            .Distinct().Take(FrequentCount).ToList();
        var shown = first.ToHashSet();
        var groups = new List<SymbolGroup> { new(Tr("자주 쓰는 이모지", "Frequent emoji"), Tr("자주 쓰는 것", "Frequent"), first) };
        var starts = Themes.Select(t => Symbols.Of(t.First)?.Rank ?? 0).ToArray();
        var themes = Themes.Select(t => new SymbolGroup(t.Title, null, [])).ToArray();
        var more = new SymbolGroup(Tr("그 밖의 이모지", "More emoji"), null, []);
        foreach (var e in Symbols.All)
            if (!shown.Contains(e)) (!e.Emoji ? themes[^1] : e.Rank == 0 ? more : themes[ThemeOf(e.Rank, starts)]).Entries.Add(e);
        groups.AddRange(themes[..^1]);
        groups.Add(more);
        groups.Add(themes[^1]);
        groups.RemoveAll(g => g.Entries.Count == 0);
        return groups;
    }

    /// The theme whose start is the last one at or before `rank`.
    private static int ThemeOf(int rank, int[] starts)
    {
        int at = 0;
        for (int i = 0; i < starts.Length; i++)
            if (starts[i] <= rank && starts[i] >= starts[at]) at = i;
        return at;
    }

    private static IEnumerable<SymbolEntry> Pasted() =>
        Usage.Current.Items.Where(kv => kv.Key.StartsWith("sym:", StringComparison.Ordinal)).OrderByDescending(kv => kv.Value.Last).Select(kv => Symbols.Of(kv.Key[4..])).OfType<SymbolEntry>();
}
