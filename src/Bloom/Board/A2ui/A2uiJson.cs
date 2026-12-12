using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Bloom.Board.A2ui;

/// JSON helpers the core shares: the protocol's value-to-text rule, number reading, deep equality, and the size,
/// depth, string-length and key checks every surface value (component list, data model) goes through.
internal static class A2uiJson
{
    /// Keys a data model and a component may not have, and segments a path may not hold: they name the object
    /// machinery of the web viewer's JavaScript, and refusing them on both sides keeps one rule.
    private static readonly HashSet<string> ForbiddenKeys = new(StringComparer.Ordinal) { "__proto__", "constructor", "prototype" };

    /// Compact JSON with non-ASCII text kept as it is (what goes back to an agent and into a card field).
    public static readonly JsonSerializerOptions Compact = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static bool IsForbiddenKey(string key) => ForbiddenKeys.Contains(key);

    public static JsonValueKind KindOf(JsonNode? node) => node?.GetValueKind() ?? JsonValueKind.Null;

    public static JsonNode? Clone(JsonNode? node) => node?.DeepClone();

    public static string ToJsonText(JsonNode? node) => node is null ? "null" : node.ToJsonString(Compact);

    /// The number a JSON number holds; false for anything else.
    public static bool TryNumber(JsonNode? node, out double value)
    {
        value = 0;
        if (KindOf(node) != JsonValueKind.Number) return false;
        return double.TryParse(node!.ToJsonString(), NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }

    /// The string a JSON string holds; null for anything else.
    public static string? AsString(JsonNode? node) => KindOf(node) == JsonValueKind.String ? node!.GetValue<string>() : null;

    /// A JSON number for a double: an integral value is written without a fraction, -0 as 0.
    public static JsonNode Number(double value) => value == 0 ? JsonValue.Create(0) : JsonValue.Create(value);

    /// The protocol's text for an interpolated or string-typed value: null and absent are "", numbers and booleans in
    /// their usual form, objects and arrays as compact JSON.
    public static string ToText(JsonNode? node)
    {
        switch (KindOf(node))
        {
            case JsonValueKind.Null:
            case JsonValueKind.Undefined:
                return "";
            case JsonValueKind.String:
                return node!.GetValue<string>();
            case JsonValueKind.True:
                return "true";
            case JsonValueKind.False:
                return "false";
            case JsonValueKind.Number:
                return TryNumber(node, out double d) ? NumberText(d) : node!.ToJsonString();
            default:
                return ToJsonText(node);
        }
    }

    /// A number the way JavaScript prints it for the cases that matter here: integers without a fraction, the
    /// shortest round-trip digits otherwise.
    public static string NumberText(double value)
    {
        if (double.IsNaN(value)) return "NaN";
        if (double.IsInfinity(value)) return value > 0 ? "Infinity" : "-Infinity";
        if (value == 0) return "0";
        if (Math.Abs(value) < 1e21 && value == Math.Floor(value)) return value.ToString("0", CultureInfo.InvariantCulture);
        return value.ToString("R", CultureInfo.InvariantCulture).Replace("E", "e", StringComparison.Ordinal);
    }

    /// Structural equality; numbers compare by value, object keys in any order.
    public static bool DeepEquals(JsonNode? a, JsonNode? b)
    {
        var ka = KindOf(a);
        var kb = KindOf(b);
        if (ka == JsonValueKind.Undefined) ka = JsonValueKind.Null;
        if (kb == JsonValueKind.Undefined) kb = JsonValueKind.Null;
        if (ka != kb) return false;
        switch (ka)
        {
            case JsonValueKind.Null:
            case JsonValueKind.True:
            case JsonValueKind.False:
                return true;
            case JsonValueKind.Number:
                return TryNumber(a, out double x) && TryNumber(b, out double y) && x.Equals(y);
            case JsonValueKind.String:
                return string.Equals(a!.GetValue<string>(), b!.GetValue<string>(), StringComparison.Ordinal);
            case JsonValueKind.Array:
                var la = a!.AsArray();
                var lb = b!.AsArray();
                if (la.Count != lb.Count) return false;
                for (int i = 0; i < la.Count; i++)
                {
                    if (!DeepEquals(la[i], lb[i])) return false;
                }
                return true;
            default:
                var oa = a!.AsObject();
                var ob = b!.AsObject();
                if (oa.Count != ob.Count) return false;
                foreach (var (key, value) in oa)
                {
                    if (!ob.TryGetPropertyValue(key, out var other) || !DeepEquals(value, other)) return false;
                }
                return true;
        }
    }

    /// UTF-8 size of the value written compactly.
    public static int Utf8Size(JsonNode? node) => Encoding.UTF8.GetByteCount(ToJsonText(node));

    /// Refuses a data model past the data limits: its size, its nesting, a string's length, a forbidden key, or a root
    /// that is not an object. What a guest writes into a card and what an agent or the user writes all pass here.
    public static void CheckData(JsonNode? data, string? path = null)
    {
        if (KindOf(data) != JsonValueKind.Object)
        {
            throw new A2uiException(A2uiErrorKind.Data, "The data model must be a JSON object.", path);
        }
        int size = Utf8Size(data);
        if (size > A2uiLimits.MaxDataBytes)
        {
            throw new A2uiException(A2uiErrorKind.Data, $"The data model is {size} bytes; the limit is {A2uiLimits.MaxDataBytes}.", path);
        }
        CheckTree(data, 0, A2uiLimits.MaxDataDepth, A2uiErrorKind.Data, path ?? "");
    }

    /// Refuses a component list past the component limits: its size, the number of components, nesting inside a
    /// component, a string's length, or a forbidden key.
    public static void CheckComponents(JsonArray components, string path)
    {
        if (components.Count > A2uiLimits.MaxComponents)
        {
            throw new A2uiException(A2uiErrorKind.Validation, $"A surface may hold {A2uiLimits.MaxComponents} components; this one has {components.Count}.", path);
        }
        int size = Utf8Size(components);
        if (size > A2uiLimits.MaxComponentsBytes)
        {
            throw new A2uiException(A2uiErrorKind.Validation, $"The component list is {size} bytes; the limit is {A2uiLimits.MaxComponentsBytes}.", path);
        }
        CheckTree(components, 0, A2uiLimits.MaxDataDepth + 1, A2uiErrorKind.Recursion, path);
    }

    /// Walks a value for nesting past `maxDepth`, strings past MaxStringLength and forbidden keys.
    public static void CheckTree(JsonNode? node, int depth, int maxDepth, A2uiErrorKind depthKind, string path)
    {
        switch (KindOf(node))
        {
            case JsonValueKind.String:
                if (node!.GetValue<string>().Length > A2uiLimits.MaxStringLength)
                {
                    throw new A2uiException(A2uiErrorKind.Data, $"A string is longer than {A2uiLimits.MaxStringLength} characters.", path);
                }
                return;
            case JsonValueKind.Array:
                if (depth >= maxDepth) throw new A2uiException(depthKind, $"Global recursion limit exceeded: nesting deeper than {maxDepth}.", path);
                var list = node!.AsArray();
                for (int i = 0; i < list.Count; i++) CheckTree(list[i], depth + 1, maxDepth, depthKind, path + "/" + i.ToString(CultureInfo.InvariantCulture));
                return;
            case JsonValueKind.Object:
                if (depth >= maxDepth) throw new A2uiException(depthKind, $"Global recursion limit exceeded: nesting deeper than {maxDepth}.", path);
                foreach (var (key, value) in node!.AsObject())
                {
                    string at = path + "/" + A2uiPointer.Escape(key);
                    if (IsForbiddenKey(key)) throw new A2uiException(A2uiErrorKind.Data, $"The key '{key}' is not allowed.", at);
                    if (key.Length > A2uiLimits.MaxStringLength) throw new A2uiException(A2uiErrorKind.Data, "A key is too long.", at);
                    CheckTree(value, depth + 1, maxDepth, depthKind, at);
                }
                return;
        }
    }

    /// The object's properties as a list, so a caller may change the object while it walks them.
    public static List<KeyValuePair<string, JsonNode?>> Entries(JsonObject obj) => obj.ToList();
}
