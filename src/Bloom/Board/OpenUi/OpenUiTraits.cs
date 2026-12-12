using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;

namespace Bloom.Board.OpenUi;

/// What a LibrarySpec's schema cannot say but a session needs: which components are forms (and the prop naming the
/// form), which are inputs, and which trigger actions. Bloom keeps these in the LibrarySpec's own `traits` object:
/// { "forms": { "Form": "name" }, "fields": { "Input": { "name", "value", "default"?, "rules"? } },
///   "actions": { "Button": { "action", "label", "defaultToAssistant"? } } }.
internal sealed class OpenUiTraits
{
    private const string DefaultRulesProp = "rules";

    public static readonly OpenUiTraits None = new();

    /// Form components by name, with the prop that holds the form name.
    public IReadOnlyDictionary<string, string> Forms { get; private init; } = new Dictionary<string, string>();

    public IReadOnlyDictionary<string, OpenUiFieldTrait> Fields { get; private init; } = new Dictionary<string, OpenUiFieldTrait>();

    public IReadOnlyDictionary<string, OpenUiActionTrait> Actions { get; private init; } = new Dictionary<string, OpenUiActionTrait>();

    /// Reads a `traits` object; null gives no traits.
    public static OpenUiTraits Read(JsonObject? traits)
    {
        if (traits is null) return None;
        var forms = new Dictionary<string, string>(StringComparer.Ordinal);
        var fields = new Dictionary<string, OpenUiFieldTrait>(StringComparer.Ordinal);
        var actions = new Dictionary<string, OpenUiActionTrait>(StringComparer.Ordinal);
        if (traits["forms"] is JsonObject f)
        {
            foreach (var (name, prop) in f) forms[name] = Text(prop) ?? throw Bad("forms." + name);
        }
        if (traits["fields"] is JsonObject fs)
        {
            foreach (var (name, node) in fs)
            {
                if (node is not JsonObject o) throw Bad("fields." + name);
                fields[name] = new OpenUiFieldTrait(
                    Text(o["name"]) ?? throw Bad("fields." + name + ".name"),
                    Text(o["value"]) ?? throw Bad("fields." + name + ".value"),
                    Text(o["default"]),
                    Text(o["rules"]) ?? DefaultRulesProp);
            }
        }
        if (traits["actions"] is JsonObject acts)
        {
            foreach (var (name, node) in acts)
            {
                if (node is not JsonObject o) throw Bad("actions." + name);
                actions[name] = new OpenUiActionTrait(
                    Text(o["action"]) ?? throw Bad("actions." + name + ".action"),
                    Text(o["label"]) ?? throw Bad("actions." + name + ".label"),
                    o["defaultToAssistant"] is JsonValue v && v.TryGetValue(out bool b) && b);
            }
        }
        return new OpenUiTraits { Forms = forms, Fields = fields, Actions = actions };
    }

    private static string? Text(JsonNode? node) => node is JsonValue v && v.TryGetValue(out string? s) ? s : null;

    private static FormatException Bad(string where) => new("LibrarySpec traits: " + where + " is not well formed");
}
