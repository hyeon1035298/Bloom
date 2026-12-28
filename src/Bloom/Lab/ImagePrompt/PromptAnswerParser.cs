using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Bloom.Lab;

/// Reads the AI's JSON answer for the prompts. Forgiving about the shape (`layers` as a list or as an object keyed by
/// slot, `prompt` or `oneLine`, a tag like "[L3]" in front of a prompt) and strict about what matters: something to use.
internal static partial class PromptAnswerParser
{
    public const int Slots = 9;

    public static (PromptAnswer? answer, string? error) Parse(string text)
    {
        string? json = JsonBlock.Find(text);
        if (json is null) return (null, "no JSON object in the answer");
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        string oneLine = Clean(Text(root, "oneLine", "one_line", "oneline", "line", "prompt"));
        var layers = Layers(root);
        if (oneLine.Length == 0 && layers.All(l => l.Prompt.Length == 0)) return (null, "the answer has no prompts");
        string title = Clean(Text(root, "title", "name"));
        string reply = Text(root, "reply", "message", "summary").Trim();
        return (new PromptAnswer(title.Length > 0 ? title : null, reply.Length > 0 ? reply : null, oneLine, layers), null);
    }

    private static List<PromptLayer> Layers(JsonElement root)
    {
        var slots = Enumerable.Range(0, Slots).Select(i => new PromptLayer("L" + i, "", "")).ToList();
        if (!TryGet(root, "layers", out var layers)) return slots;
        var entries = new List<(string? key, JsonElement value)>();
        if (layers.ValueKind == JsonValueKind.Array)
            foreach (var item in layers.EnumerateArray()) entries.Add((null, item));
        else if (layers.ValueKind == JsonValueKind.Object)
            foreach (var p in layers.EnumerateObject()) entries.Add((p.Name, p.Value));
        int next = 0;
        foreach (var (key, value) in entries)
        {
            string name = "", prompt = "";
            string? id = key;
            LayerBox? box = null;
            if (value.ValueKind == JsonValueKind.String) prompt = value.GetString() ?? "";
            else if (value.ValueKind == JsonValueKind.Object)
            {
                prompt = Text(value, "prompt", "text", "description");
                name = Text(value, "name", "label", "title");
                id ??= Text(value, "id", "layer", "slot");
                foreach (string place in BoxNames)
                    if (box is null && TryGet(value, place, out var where)) box = LayerBox.Read(where);
            }
            int slot = SlotOf(id) ?? next;
            next = slot + 1;
            if (slot < 0 || slot >= Slots) continue;
            string words = Clean(prompt);
            slots[slot] = new PromptLayer("L" + slot, name.Trim(), words, words.Length > 0 ? box : null);
        }
        return slots;
    }

    private static readonly string[] BoxNames = ["box", "place", "position", "bounds"];

    /// 0–8 from "L3", "l3" or "3"; null for anything else.
    private static int? SlotOf(string? id)
    {
        if (id is null) return null;
        var m = SlotId().Match(id.Trim());
        return m.Success ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : null;
    }

    [GeneratedRegex(@"^L?(\d)$", RegexOptions.IgnoreCase)]
    private static partial Regex SlotId();

    [GeneratedRegex(@"^\s*\[?\s*L[0-8]\s*[\]:.\-]\s*", RegexOptions.IgnoreCase)]
    private static partial Regex LeadingTag();

    /// A prompt without the "[L3]" or "L3:" tag a model may put in front of it, and without surrounding space.
    private static string Clean(string s) => LeadingTag().Replace(s, "").Trim();

    private static string Text(JsonElement o, params string[] names) =>
        names.Select(n => TryGet(o, n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null).FirstOrDefault(s => !string.IsNullOrWhiteSpace(s)) ?? "";

    private static bool TryGet(JsonElement o, string name, out JsonElement value)
    {
        foreach (var p in o.EnumerateObject())
            if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                value = p.Value;
                return true;
            }
        value = default;
        return false;
    }
}
