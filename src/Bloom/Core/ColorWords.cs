using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Media;

namespace Bloom.Core;

/// Colours typed as words: CSS's named colours (W3C, Assets\css-colors.tsv: "coral", "cornflowerblue"), Tailwind's
/// tokens (TailwindColors: "blue-500") and everyday Korean colour words with their English names (Bloom's own list,
/// Assets\color-words.tsv: "남색", "연분홍", "burgundy"). Exact words only, case and spaces aside, looked up in a
/// dictionary read the first time a word is asked for. A word can also be an ordinary search, so what finds one here
/// is shown below the search's own results (Engine.ColorWords), unlike a colour code (ColorCss).
internal static class ColorWords
{
    /// Longer than any colour word: the line is a search.
    private const int MaxWord = 32;

    private static readonly Lazy<Dictionary<string, (Color color, string? ko, string label)>> words = new(Read);

    public static ColorWord? Find(string text)
    {
        var t = text.AsSpan().Trim();
        if (t.Length is 0 or > MaxWord) return null;
        if (TailwindColors.Find(t) is { } tw) return new ColorWord(tw, t.ToString().ToLowerInvariant());
        Span<char> key = stackalloc char[t.Length];
        int n = 0;
        foreach (char ch in t)
            if (!char.IsWhiteSpace(ch)) key[n++] = ch;
        if (!words.Value.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(key[..n], out var w)) return null;
        return new ColorWord(w.color, w.ko is null ? w.label : Tr(w.ko, w.label));
    }

    /// CSS's keywords first, so "navy" is CSS's navy; then each Korean word and English name, spaces left out
    /// ("sky blue" as "skyblue").
    private static Dictionary<string, (Color, string?, string)> Read()
    {
        var map = new Dictionary<string, (Color, string?, string)>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in Rows("Bloom.Assets.css-colors.tsv", 2))
            if (ColorCss.Parse(f[1]) is { } c) map.TryAdd(f[0], (c, null, f[0]));
        foreach (var f in Rows("Bloom.Assets.color-words.tsv", 3))
        {
            if (ColorCss.Parse(f[0]) is not { } c) continue;
            var ko = f[1].Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (ko.Length == 0) continue;
            foreach (string word in ko) map.TryAdd(word.Replace(" ", "", StringComparison.Ordinal), (c, ko[0], f[2]));
            map.TryAdd(f[2].Replace(" ", "", StringComparison.Ordinal), (c, ko[0], f[2]));
        }
        return map;
    }

    /// The tab-separated rows of an embedded list with at least `fields` fields; lines from "# " are notes (a row may
    /// start with a #RRGGBB).
    private static IEnumerable<string[]> Rows(string resource, int fields)
    {
        using var stream = EmbeddedFile.Open(resource);
        if (stream is null) yield break;
        using var reader = new StreamReader(stream);
        while (reader.ReadLine() is { } line)
        {
            if (line.Length == 0 || line.StartsWith("# ", StringComparison.Ordinal)) continue;
            var f = line.Split('\t', StringSplitOptions.TrimEntries);
            if (f.Length >= fields) yield return f;
        }
    }
}
