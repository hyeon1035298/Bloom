using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Windows.Media;

namespace Bloom.Core;

/// uiGradients (github.com/ghosh/uiGradients, MIT, third_party\uiGradients): its named gradients, from its
/// gradients.json embedded as published (Assets\uigradients.json). Read the first time the colour view asks for them;
/// the names are the collection's own, shown as they are in every language.
internal static class UiGradients
{
    /// The collection's name, the same in every language.
    public const string Name = "uiGradients";

    private static readonly Lazy<IReadOnlyList<(string name, Color[] stops)>> all = new(Read);

    /// Every gradient that reads: a name and two colours or more.
    public static IReadOnlyList<(string name, Color[] stops)> All => all.Value;

    /// Two gradients closer than this as drawn (Oklch.Apart) look alike.
    private const double LookAlike = 0.05;

    /// The `count` gradients nearest the colour, the nearest first, by OKLab distance anchored at their colours
    /// (Oklch.ToGradient). One that looks like a gradient already chosen, or like one of the colour's own suggestions
    /// (ColorBook.Suggest, listed above them), is passed over for the next, so the ones shown differ from each other and
    /// from the suggestions. The collection lists a few gradients twice under two names: the twin ranks right after the
    /// first (same distance, later in the file) and looks exactly like it, so only the first can be shown.
    public static IEnumerable<(string name, Color[] stops)> Near(Color c, int count)
    {
        var all = All;
        var shown = ColorBook.Suggest(c).Select(s => s.stops).ToList();
        var order = Enumerable.Range(0, all.Count).Select(i => (i, d: Oklch.ToGradient(c, all[i].stops))).OrderBy(x => x.d).ThenBy(x => x.i);
        var picked = new List<(string name, Color[] stops)>();
        foreach (var (i, _) in order)
        {
            if (picked.Count == count) break;
            var g = all[i];
            if (shown.Any(s => Oklch.Apart(s, g.stops) < LookAlike)) continue;
            picked.Add(g);
            shown.Add(g.stops);
        }
        return picked;
    }

    private static IReadOnlyList<(string, Color[])> Read()
    {
        using var stream = EmbeddedFile.Open("Bloom.Assets.uigradients.json");
        if (stream is null) return Array.Empty<(string, Color[])>();
        using var doc = JsonDocument.Parse(stream);
        var list = new List<(string, Color[])>();
        foreach (var g in doc.RootElement.EnumerateArray())
        {
            if (!g.TryGetProperty("name", out var n) || n.GetString() is not { Length: > 0 } name) continue;
            if (!g.TryGetProperty("colors", out var cs) || cs.ValueKind != JsonValueKind.Array) continue;
            var stops = cs.EnumerateArray().Select(x => x.ValueKind == JsonValueKind.String ? ColorBook.Parse(x.GetString()!) : null).ToList();
            if (stops.Count >= 2 && stops.All(s => s is not null)) list.Add((name, stops.Select(s => s!.Value).ToArray()));
        }
        return list;
    }
}
