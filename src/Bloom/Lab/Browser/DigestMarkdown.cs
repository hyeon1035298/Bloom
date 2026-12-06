using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace Bloom.Lab;

/// The style digest of a page (the JSON that Scripts\digest.js returns) as the text an AI reads: the measured values,
/// biggest first. Mirrors extract-taste's measure.mjs `digestMarkdown` line for line.
internal static class DigestMarkdown
{
    private const int FirstScreenCanvasPercent = 15;

    public static string Build(JsonElement d)
    {
        var page = d.GetProperty("page");
        var media = d.GetProperty("media");
        int drawn = Int(d, "drawn");
        var parts = new List<string>
        {
            $"# {Text(d, "title")}\n{Text(d, "url")}\nviewport {Text(d, "viewport")}px · page {Text(d, "height")}px tall · background {Text(page, "background")} · color-scheme {Text(d, "colorScheme")}"
                + (Has(d, "themeColor") ? " · theme-color " + Text(d, "themeColor") : ""),
            $"media: {Text(media, "img")} img, {Text(media, "svg")} svg, {Text(media, "video")} video, {Text(media, "canvas")} canvas"
                + (drawn >= FirstScreenCanvasPercent
                    ? $"\n⚠ {drawn}% of the first screen is canvas, video or iframe: this digest cannot see inside it. Measure those parts from the screenshots (crop, pick) or from code."
                    : ""),
            Section("Fonts loaded", Strings(d, "fontsLoaded")),
            Section("@font-face files", Strings(d, "fontFaces")),
            Section("Type (family · size/line-height · weight · tracking · tag), weighted by characters", Rows(d, "type", r => $"{r.Value}  ×{r.Weight}  \"{r.Sample}\"")),
            Section("Text colours, by characters", Rows(d, "ink", Plain)),
            Section("Fills, by area", Rows(d, "fill", Plain)),
            Section("Borders", Rows(d, "lines", Plain)),
            Section("Radii", Rows(d, "radius", r => $"{r.Value}  ×{r.Weight}  ({r.Sample})")),
            Section("Shadows", Rows(d, "shadow", r => $"{r.Value}  ×{r.Weight}  ({r.Sample})")),
            Section("Gradients", Rows(d, "gradients", Plain)),
            Section("Filters", Rows(d, "filters", Plain)),
            Section("Spacing values", Rows(d, "spacing", Plain)),
            Section("Max widths", Rows(d, "maxWidths", Plain)),
            Section("Transitions", Rows(d, "transitions", Plain)),
            Section("Animations", Rows(d, "animations", Plain)),
            Section("Keyframes used on this page", Strings(d, "keyframes")),
            Strings(d, "unusedKeyframes") is { Count: > 0 } unused
                ? "\n## Keyframes in the CSS but on no element of this page\nNot evidence of motion here: build motion only from what is used above or seen in the shots.\n" + string.Join(", ", unused) + "\n"
                : "",
            Section("Root variables", Strings(d, "vars")),
        };
        return string.Join('\n', parts);
    }

    private readonly record struct Row(string Value, string Weight, string Sample);

    private static string Plain(Row r) => $"{r.Value}  ×{r.Weight}";

    private static string Section(string title, IEnumerable<string> lines)
    {
        var all = lines.ToList();
        return all.Count == 0 ? "" : $"\n## {title}\n" + string.Join('\n', all.Select(l => "- " + l)) + "\n";
    }

    private static IEnumerable<string> Rows(JsonElement d, string name, Func<Row, string> line) =>
        d.TryGetProperty(name, out var rows) && rows.ValueKind == JsonValueKind.Array
            ? rows.EnumerateArray().Select(r => line(new Row(Text(r, "value"), Text(r, "weight"), Text(r, "sample"))))
            : [];

    private static List<string> Strings(JsonElement d, string name) =>
        d.TryGetProperty(name, out var items) && items.ValueKind == JsonValueKind.Array
            ? items.EnumerateArray().Select(i => i.ValueKind == JsonValueKind.String ? i.GetString() ?? "" : i.GetRawText()).ToList()
            : [];

    /// A property as JavaScript prints it in a template: strings and numbers as they are, null and a missing one as the
    /// words JavaScript uses.
    private static string Text(JsonElement o, string name)
    {
        if (!o.TryGetProperty(name, out var v)) return "undefined";
        return v.ValueKind switch
        {
            JsonValueKind.String => v.GetString() ?? "",
            JsonValueKind.Null => "null",
            _ => v.GetRawText(),
        };
    }

    private static bool Has(JsonElement o, string name) =>
        o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 };

    private static int Int(JsonElement o, string name) => o.TryGetProperty(name, out var v) && v.TryGetInt32(out int n) ? n : 0;
}
