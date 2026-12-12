using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Bloom.Board.OpenUi;

/// Conversion between OpenUI values and JSON (stored state, event payloads, library defaults), and structural
/// comparison of data values.
internal static class OpenUiJson
{
    /// A JSON value as an OpenUI value; numbers become doubles, object keys keep their order.
    public static OpenUiValue FromJson(JsonNode? node)
    {
        switch (node)
        {
            case null:
                return OpenUiValue.Null;
            case JsonArray array:
                var items = new OpenUiValue[array.Count];
                for (int i = 0; i < items.Length; i++) items[i] = FromJson(array[i]);
                return OpenUiValue.Array(items);
            case JsonObject obj:
                var fields = new OrderedDictionary<string, OpenUiValue>(StringComparer.Ordinal);
                foreach (var (key, value) in obj)
                {
                    if (!OpenUiValue.IsForbiddenKey(key)) fields[key] = FromJson(value);
                }
                return OpenUiValue.Object(fields);
        }
        return node.GetValueKind() switch
        {
            JsonValueKind.String => OpenUiValue.Str(node.GetValue<string>()),
            JsonValueKind.Number => OpenUiValue.Num(double.Parse(node.ToJsonString(), NumberStyles.Float, CultureInfo.InvariantCulture)),
            JsonValueKind.True => OpenUiValue.True,
            JsonValueKind.False => OpenUiValue.False,
            _ => OpenUiValue.Null,
        };
    }

    /// The value as JSON. A number that is not finite, a component, an action plan or an expression has no JSON form
    /// and writes null; a binding writes its current value.
    public static JsonNode? ToJson(OpenUiValue value)
    {
        switch (value.Kind)
        {
            case OpenUiValueKind.Boolean:
                return JsonValue.Create(value.Boolean);
            case OpenUiValueKind.Number:
                return double.IsFinite(value.Number) ? JsonValue.Create(value.Number == 0 ? 0 : value.Number) : null;
            case OpenUiValueKind.String:
                return JsonValue.Create(value.Text);
            case OpenUiValueKind.Array:
                var array = new JsonArray();
                foreach (var item in value.Items) array.Add(ToJson(item));
                return array;
            case OpenUiValueKind.Object:
                var obj = new JsonObject();
                foreach (var (key, field) in value.Fields) obj[key] = ToJson(field);
                return obj;
            case OpenUiValueKind.Binding:
                return ToJson(value.Current ?? OpenUiValue.Null);
            default:
                return null;
        }
    }

    /// Whether two data values are equal by content: numbers and strings by value, arrays item by item, objects by
    /// the same keys with equal values in any order. Other kinds compare by identity.
    public static bool DeepEquals(OpenUiValue a, OpenUiValue b)
    {
        if (ReferenceEquals(a, b)) return true;
        if (a.Kind != b.Kind) return false;
        switch (a.Kind)
        {
            case OpenUiValueKind.Null:
                return true;
            case OpenUiValueKind.Boolean:
                return a.Boolean == b.Boolean;
            case OpenUiValueKind.Number:
                return a.Number.Equals(b.Number);
            case OpenUiValueKind.String:
                return string.Equals(a.Text, b.Text, StringComparison.Ordinal);
            case OpenUiValueKind.Array:
                if (a.Items.Count != b.Items.Count) return false;
                for (int i = 0; i < a.Items.Count; i++)
                {
                    if (!DeepEquals(a.Items[i], b.Items[i])) return false;
                }
                return true;
            case OpenUiValueKind.Object:
                if (a.Fields.Count != b.Fields.Count) return false;
                foreach (var (key, value) in a.Fields)
                {
                    if (!b.Fields.TryGetValue(key, out var other) || !DeepEquals(value, other)) return false;
                }
                return true;
            default:
                return false;
        }
    }

    /// The UTF-8 size of a JSON value as compact text.
    public static int Utf8Size(JsonNode? node) => node is null ? 4 : Encoding.UTF8.GetByteCount(node.ToJsonString());

    /// How deeply objects and arrays nest (a scalar is 0).
    public static int Depth(JsonNode? node)
    {
        int deepest = 0;
        var stack = new Stack<(JsonNode? Node, int Depth)>();
        stack.Push((node, 0));
        while (stack.Count > 0)
        {
            var (current, depth) = stack.Pop();
            if (current is JsonObject obj)
            {
                deepest = Math.Max(deepest, depth + 1);
                foreach (var (_, child) in obj) stack.Push((child, depth + 1));
            }
            else if (current is JsonArray array)
            {
                deepest = Math.Max(deepest, depth + 1);
                foreach (var child in array) stack.Push((child, depth + 1));
            }
        }
        return deepest;
    }
}
