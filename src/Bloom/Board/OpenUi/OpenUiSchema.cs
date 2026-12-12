using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

namespace Bloom.Board.OpenUi;

/// Checks a value against a prop's JSON Schema (spec/language.md, sections 8.2 and 8.4). Objects and arrays are
/// checked key by key and item by item, scalar leaves by type and enum, and a component only by its position.
/// Every violation is reported; then the edge rule applies at each level: a schema default steps in, an invalid
/// optional key or any array item is left out, and an invalid required key makes its parent invalid.
/// Validate never changes a value: it returns the value itself, a cleaned copy, or null for invalid.
internal static class OpenUiSchema
{
    private static readonly string[] CompositeKeys = ["$ref", "anyOf", "oneOf", "allOf"];

    public static OpenUiValue? Validate(OpenUiValue value, JsonNode? schema, string component, string path, OpenUiIssues issues)
    {
        if (schema is not JsonObject s) return value;
        // Absence is the parent's required check; expressions, bindings and plans are checked when they run.
        if (value.Kind is OpenUiValueKind.Null or OpenUiValueKind.Expression or OpenUiValueKind.Binding or OpenUiValueKind.Action) return value;
        if (value.Kind == OpenUiValueKind.Node) return ElementPosition(value.Node!, s, component, path, issues) ? null : value;
        if (IsComposite(s))
        {
            // Data in a slot that takes only components is invalid; other composite slots are not checked.
            if (!IsOnlyComponentSlot(s, issues.Library)) return value;
            string actual = value.Kind switch
            {
                OpenUiValueKind.Array => "array",
                OpenUiValueKind.Object => "plain object",
                _ => OpenUiCoercion.TypeOf(value),
            };
            issues.TypeMismatch(component, path, string.Join(" | ", SlotRefNames(s)), actual);
            return null;
        }
        return Text(s["type"]) switch
        {
            "object" => ObjectValue(value, s, component, path, issues),
            "array" => ArrayValue(value, s, component, path, issues),
            _ => Leaf(value, s, component, path, issues) ? null : value,
        };
    }

    /// What an invalid value becomes on its edge: the default when there is one, else nothing for an optional edge
    /// (value null) or invalid for a required one (returns false).
    public static bool ResolveInvalid(bool required, bool hasDefault, OpenUiValue fallback, out OpenUiValue? value)
    {
        value = hasDefault ? fallback : null;
        return hasDefault || !required;
    }

    /// A schema fragment's `default`, when it has one (a `default: null` counts).
    public static bool DefaultOf(JsonNode? schema, out OpenUiValue value)
    {
        if (schema is JsonObject s && s.TryGetPropertyValue("default", out var node))
        {
            value = OpenUiJson.FromJson(node);
            return true;
        }
        value = OpenUiValue.Null;
        return false;
    }

    private static bool IsComposite(JsonObject s) => CompositeKeys.Any(s.ContainsKey);

    private static string? Text(JsonNode? node) => node is JsonValue v && v.TryGetValue(out string? t) ? t : null;

    private static string JsType(OpenUiValue value) => value.Kind == OpenUiValueKind.Array ? "array" : OpenUiCoercion.TypeOf(value);

    /// A component in a slot declaring a plain-data shape can never fit; slots that admit components and
    /// unconstrained slots are left alone.
    private static bool ElementPosition(OpenUiNode element, JsonObject s, string component, string path, OpenUiIssues issues)
    {
        if (IsComposite(s)) return false;
        string? type = Text(s["type"]);
        if (type is null && s["enum"] is not JsonArray && !s.ContainsKey("const")) return false;
        issues.TypeMismatch(component, path, type ?? "a literal value", $"component \"{element.Type}\"");
        return true;
    }

    /// The `$ref` names a slot allows: one for `$ref`, several for anyOf or oneOf (null for an option without one).
    private static IEnumerable<string?> SlotRefNames(JsonObject s)
    {
        var options = (s["anyOf"] ?? s["oneOf"]) is JsonArray list ? list.Select(o => o as JsonObject) : [s];
        return options.Select(o => Text(o?["$ref"]) is { } target ? target[(target.LastIndexOf('/') + 1)..] : null);
    }

    private static bool IsOnlyComponentSlot(JsonObject s, OpenUiLibrary? library)
    {
        var names = SlotRefNames(s).ToList();
        return library is not null && names.Count > 0 && names.All(n => n is not null && library.Component(n) is not null);
    }

    /// An object slot: required keys first (an absent or null one fills silently from its default), then every
    /// declared key that is present. Required-key checks wait for the end of the stream.
    private static OpenUiValue? ObjectValue(OpenUiValue value, JsonObject s, string component, string path, OpenUiIssues issues)
    {
        if (value.Kind != OpenUiValueKind.Object)
        {
            issues.TypeMismatch(component, path, "object", JsType(value));
            return null;
        }
        var props = s["properties"] as JsonObject;
        var required = (s["required"] as JsonArray)?.Select(Text).OfType<string>().ToList() ?? [];
        OrderedDictionary<string, OpenUiValue>? copy = null;
        bool invalid = false;
        if (!issues.Partial)
        {
            foreach (string key in required)
            {
                bool present = value.Fields.TryGetValue(key, out var field);
                if (present && !field!.IsNull) continue;
                if (DefaultOf(props?[key], out var fallback))
                {
                    (copy ??= Copy(value))[key] = fallback;
                    continue;
                }
                issues.MissingRequired(component, path + "/" + key, present, null);
                invalid = true;
            }
        }
        if (props is not null)
        {
            foreach (var (key, sub) in props)
            {
                if (!value.Fields.TryGetValue(key, out var field)) continue;
                var next = Validate(field, sub, component, path + "/" + key, issues);
                if (next is null)
                {
                    bool hasDefault = DefaultOf(sub, out var fallback);
                    if (!ResolveInvalid(required.Contains(key), hasDefault, fallback, out next))
                    {
                        invalid = true;
                        continue;
                    }
                }
                if (ReferenceEquals(next, field)) continue;
                copy ??= Copy(value);
                if (next is null) copy.Remove(key);
                else copy[key] = next;
            }
        }
        if (invalid) return null;
        return copy is null ? value : OpenUiValue.Object(copy);
    }

    private static OrderedDictionary<string, OpenUiValue> Copy(OpenUiValue obj) => new(obj.Fields, StringComparer.Ordinal);

    /// An array slot: invalid items are left out; error paths keep the original indices.
    private static OpenUiValue? ArrayValue(OpenUiValue value, JsonObject s, string component, string path, OpenUiIssues issues)
    {
        if (value.Kind != OpenUiValueKind.Array)
        {
            issues.TypeMismatch(component, path, "array", JsType(value));
            return null;
        }
        if (s["items"] is not JsonObject items) return value;
        List<OpenUiValue>? copy = null;
        for (int i = 0; i < value.Items.Count; i++)
        {
            var item = value.Items[i];
            var next = Validate(item, items, component, path + "/" + i.ToString(System.Globalization.CultureInfo.InvariantCulture), issues);
            if (!ReferenceEquals(next, item) && copy is null) copy = value.Items.Take(i).ToList();
            if (copy is not null && next is not null) copy.Add(next);
        }
        return copy is null ? value : OpenUiValue.Array(copy);
    }

    /// A scalar or enum leaf. Enum membership waits for the end of the stream, since a partial literal may still
    /// grow into a member; a wrong scalar type never becomes right, so that check runs at once.
    private static bool Leaf(OpenUiValue value, JsonObject s, string component, string path, OpenUiIssues issues)
    {
        List<JsonNode?>? members = s["enum"] is JsonArray e ? [.. e] : s.TryGetPropertyValue("const", out var c) ? [c] : null;
        string? expected = members is not null ? null : Text(s["type"]) switch
        {
            "string" => "string",
            "number" or "integer" => "number",
            "boolean" => "boolean",
            _ => null,
        };
        if (members is null && expected is null) return false;
        if (members is not null)
        {
            if (issues.Partial) return false;
            if (value.Kind is not (OpenUiValueKind.String or OpenUiValueKind.Number or OpenUiValueKind.Boolean)) return false;
            if (members.Any(m => OpenUiCoercion.StrictEquals(OpenUiJson.FromJson(m), value))) return false;
            issues.TypeMismatch(component, path, "one of [" + string.Join(", ", members.Select(m => m?.ToJsonString() ?? "null")) + "]",
                OpenUiJson.ToJson(value)?.ToJsonString() ?? "null");
            return true;
        }
        if (OpenUiCoercion.TypeOf(value) == expected) return false;
        issues.TypeMismatch(component, path, expected!, JsType(value));
        return true;
    }
}
