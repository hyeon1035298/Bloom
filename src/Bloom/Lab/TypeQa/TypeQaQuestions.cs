using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Bloom.Lab;

/// The fixed intake questions of one type-qa mode (glyphs or compare), in asking order, read from the engine's own table.
/// Markdown is the text the tool's `questions` command prints; Export the export rules shown with the glyphs questions.
internal sealed record TypeQaQuestions(
    string Mode,
    string Title,
    string Intro,
    IReadOnlyList<TypeQaQuestion> Questions,
    IReadOnlyList<string> Export,
    IReadOnlyList<string> Lettering,
    string Markdown)
{
    /// Parses `questions <mode> --json`. Throws InvalidDataException when it is not that shape.
    public static TypeQaQuestions Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var questions = root.GetProperty("questions").EnumerateArray().Select(Question).ToList();
            if (questions.Count == 0) throw new InvalidDataException("no questions");
            return new TypeQaQuestions(Text(root, "mode"), Text(root, "title"), Text(root, "intro"), questions,
                Strings(root, "export"), Strings(root, "lettering"), Text(root, "markdown"));
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            throw new InvalidDataException("type-qa questions: " + e.Message, e);
        }
    }

    private static TypeQaQuestion Question(JsonElement q) => new(
        q.GetProperty("number").GetInt32(),
        Text(q, "id"),
        Text(q, "text"),
        Text(q, "kind"),
        Text(q, "when"),
        Strings(q, "made"),
        Strings(q, "size"),
        Optional(q, "trait"),
        Optional(q, "flag"),
        Optional(q, "num"),
        Optional(q, "note"),
        q.GetProperty("exclusive").EnumerateArray().Select(p => (p[0].GetString()!, p[1].GetString()!)).ToList(),
        q.GetProperty("options").EnumerateArray().Select(o => new TypeQaOption(Text(o, "value"), Text(o, "label"), Text(o, "desc"), Text(o, "flag"))).ToList());

    private static string Text(JsonElement e, string name) => e.GetProperty(name).GetString() ?? throw new InvalidDataException(name + " is null");

    private static string? Optional(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static List<string> Strings(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array ? v.EnumerateArray().Select(s => s.GetString() ?? "").ToList() : [];
}
