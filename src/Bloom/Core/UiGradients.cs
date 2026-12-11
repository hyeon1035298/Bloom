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

    /// The `count` gradients nearest the colour, by OKLab distance to the path through their colours, the nearest first.
    public static IEnumerable<(string name, Color[] stops)> Near(Color c, int count) => All.OrderBy(g => Oklch.ToPath(c, g.stops)).Take(count);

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
