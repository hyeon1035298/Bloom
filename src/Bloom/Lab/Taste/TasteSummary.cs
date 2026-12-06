using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using Bloom.Core;

namespace Bloom.Lab;

/// What the AI says its canvas holds, for the result's cards: colours, fonts, the type scale and the rules. Read from the
/// small JSON the AI writes beside the canvas (taste.md); anything off in it is left out rather than failing the run.
internal sealed record TasteSummary(
    string Feels,
    IReadOnlyList<TasteColor> Colors,
    IReadOnlyList<TasteFont> Fonts,
    IReadOnlyList<TasteStep> Scale,
    IReadOnlyList<string> Rules,
    string Avoid)
{
    private const int MaxColors = 12, MaxFonts = 6, MaxSteps = 12, MaxRules = 8;

    private static readonly Regex HexColor = new(@"^#(?:[0-9a-fA-F]{3}|[0-9a-fA-F]{6})$");

    private static readonly Regex Comment = new(@"<!--([\s\S]*?)-->");
    private static readonly Regex RuleEnd = new(@"\n\s*(?:Swaps|Avoid):");
    private static readonly Regex RuleLine = new(@"^\s*(?:Rules:\s*)?-\s+(.+)$");
    private static readonly Regex RootColor = new(@"--taste-([a-z0-9-]+)\s*:\s*(#[0-9a-fA-F]{3}(?:[0-9a-fA-F]{3})?)\b");

    public static readonly TasteSummary Empty = new("", [], [], [], [], "");

    /// How the summary is read: a model's trailing commas and comments are let through.
    public static readonly JsonDocumentOptions Reading = new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };

    public bool IsEmpty => Colors.Count == 0 && Fonts.Count == 0 && Scale.Count == 0 && Rules.Count == 0 && Feels.Length == 0;

    /// The summary in `json`, or null when it is no JSON object.
    public static TasteSummary? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var doc = JsonDocument.Parse(json, Reading);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            return new TasteSummary(
                Text(root, "feels"),
                Items(root, "colors", MaxColors, Color),
                Items(root, "fonts", MaxFonts, Font),
                Items(root, "scale", MaxSteps, Step),
                Items(root, "rules", MaxRules, i => i.ValueKind == JsonValueKind.String && i.GetString()!.Trim() is { Length: > 0 } t ? t : null),
                Text(root, "avoid"));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// The summary a session kept (summary.json), else what its canvas says, else Empty.
    public static TasteSummary Saved(LabSession s)
    {
        try
        {
            if (File.Exists(TasteFiles.Summary(s)) && Parse(File.ReadAllText(TasteFiles.Summary(s))) is { IsEmpty: false } kept) return kept;
            return File.Exists(TasteFiles.Canvas(s)) ? FromCanvas(File.ReadAllText(TasteFiles.Canvas(s))) : Empty;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Error("taste summary", e);
            return Empty;
        }
    }

    /// What the canvas file itself says, for when the AI sent no JSON: the header's Feels, Rules and Avoid lines and the
    /// hex colours among its `--taste-*` values. Fonts and the type scale live in the pieces and stay empty.
    public static TasteSummary FromCanvas(string html)
    {
        string text = Comment.Matches(html).Select(m => m.Groups[1].Value).FirstOrDefault(c => c.Contains("Rules:", StringComparison.Ordinal)) ?? "";
        string feels = Line(text, "Feels"), avoid = Line(text, "Avoid");
        var rules = new List<string>();
        int at = text.IndexOf("Rules:", StringComparison.Ordinal);
        if (at >= 0)
        {
            string block = RuleEnd.Split(text[(at + "Rules:".Length)..])[0];
            foreach (string line in block.Split('\n'))
                if (RuleLine.Match(line) is { Success: true } m) rules.Add(m.Groups[1].Value.Trim());
        }
        var colors = RootColor.Matches(html).Select(m => new TasteColor(Expand(m.Groups[2].Value), m.Groups[1].Value, "")).DistinctBy(c => c.Hex).Take(MaxColors).ToList();
        return new TasteSummary(feels, colors, [], [], rules.Take(MaxRules).ToList(), avoid);
    }

    private static string Line(string header, string name) =>
        Regex.Match(header, @"^\s*" + name + @":[ \t]*(.+)$", RegexOptions.Multiline) is { Success: true } m ? m.Groups[1].Value.Trim() : "";

    /// `#abc` as `#aabbcc`, lower case.
    private static string Expand(string hex) =>
        (hex.Length == 4 ? "#" + string.Concat(hex.Skip(1).Select(c => new string(c, 2))) : hex).ToLowerInvariant();

    private static TasteColor? Color(JsonElement e)
    {
        string hex = Text(e, "hex").Trim();
        if (!HexColor.IsMatch(hex)) return null;
        return new TasteColor(hex.ToLowerInvariant(), Text(e, "role"), Text(e, "use"));
    }

    private static TasteFont? Font(JsonElement e)
    {
        string family = Text(e, "family").Trim();
        if (family.Length == 0) return null;
        var weights = e.TryGetProperty("weights", out var w) && w.ValueKind == JsonValueKind.Array
            ? w.EnumerateArray().Select(Number).OfType<double>().Select(x => (int)x).Where(x => x is >= 1 and <= 1000).Distinct().Order().ToList()
            : new List<int>();
        return new TasteFont(family, Text(e, "use"), weights);
    }

    private static TasteStep? Step(JsonElement e)
    {
        if (!e.TryGetProperty("px", out var px) || Number(px) is not { } size || size <= 0) return null;
        int weight = e.TryGetProperty("weight", out var w) && Number(w) is { } x ? (int)x : 400;
        double? line = e.TryGetProperty("line", out var l) && Number(l) is { } y && y > 0 ? y : null;
        return new TasteStep(Text(e, "role"), size, weight, line, Text(e, "tracking"));
    }

    private static List<T> Items<T>(JsonElement root, string name, int max, Func<JsonElement, T?> read) where T : class =>
        root.TryGetProperty(name, out var list) && list.ValueKind == JsonValueKind.Array
            ? list.EnumerateArray().Select(read).OfType<T>().Take(max).ToList()
            : new List<T>();

    private static string Text(JsonElement o, string name) =>
        o.ValueKind == JsonValueKind.Object && o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    /// A number given as a JSON number or as text ("16px", "16").
    private static double? Number(JsonElement e)
    {
        if (e.ValueKind == JsonValueKind.Number) return e.GetDouble();
        if (e.ValueKind != JsonValueKind.String) return null;
        var m = Regex.Match(e.GetString() ?? "", @"-?\d+(?:\.\d+)?");
        return m.Success && double.TryParse(m.Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double d) ? d : null;
    }
}
