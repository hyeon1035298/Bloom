using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Bloom.Ui;

/// A type-qa report.json as the lab's result shows it: the findings in report order and the checks it skipped (title
/// and reason). Evidence paths are made full from the report's folder.
internal sealed record TypeQaReport(string File, IReadOnlyList<TypeQaFinding> Findings, IReadOnlyList<(string Check, string Title, string Reason)> Skipped)
{
    public int Count(string verdict) => Findings.Count(f => f.Verdict == verdict);

    /// 수정 in this report: what a correction round lowers.
    public int Fixes => Count(TypeQaVerdict.Fix);

    public static TypeQaReport Load(string file) => Parse(System.IO.File.ReadAllText(file), file);

    /// Throws InvalidDataException when the text is not a type-qa report.
    public static TypeQaReport Parse(string json, string file)
    {
        string folder = Path.GetDirectoryName(Path.GetFullPath(file))!;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var findings = root.GetProperty("findings").EnumerateArray().Select(f => new TypeQaFinding(
                Text(f, "check"), Text(f, "title"), Text(f, "verdict"), Text(f, "summary"), Text(f, "fix"),
                Evidence(f, folder), Rows(f))).ToList();
            var skipped = root.TryGetProperty("skipped", out var s) && s.ValueKind == JsonValueKind.Array
                ? s.EnumerateArray().Select(k => (Text(k, "check"), Text(k, "title"), Text(k, "reason"))).ToList()
                : [];
            return new TypeQaReport(Path.GetFullPath(file), findings, skipped);
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new InvalidDataException("type-qa report: " + e.Message, e);
        }
    }

    private static List<TypeQaEvidence> Evidence(JsonElement f, string folder)
    {
        var list = new List<TypeQaEvidence>();
        if (!f.TryGetProperty("evidence", out var ev) || ev.ValueKind != JsonValueKind.Array) return list;
        foreach (var e in ev.EnumerateArray())
        {
            string? path = e.ValueKind switch
            {
                JsonValueKind.Object => e.TryGetProperty("path", out var p) ? p.GetString() : null,
                JsonValueKind.String => e.GetString(),
                _ => null,
            };
            if (string.IsNullOrEmpty(path)) continue;
            string full = Path.GetFullPath(Path.Combine(folder, path));
            if (!full.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) continue; // only the report's own pictures
            list.Add(new TypeQaEvidence(full, e.ValueKind == JsonValueKind.Object ? Text(e, "caption") : ""));
        }
        return list;
    }

    private static List<IReadOnlyList<KeyValuePair<string, string>>> Rows(JsonElement f)
    {
        var rows = new List<IReadOnlyList<KeyValuePair<string, string>>>();
        if (!f.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array) return rows;
        foreach (var item in items.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object) continue;
            rows.Add(item.EnumerateObject()
                .Where(p => !p.Name.StartsWith('_'))
                .Select(p => new KeyValuePair<string, string>(p.Name, p.Value.ValueKind switch
                {
                    JsonValueKind.String => p.Value.GetString() ?? "",
                    JsonValueKind.Null => "",
                    _ => p.Value.GetRawText(),
                }))
                .ToList());
        }
        return rows;
    }

    private static string Text(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
}
