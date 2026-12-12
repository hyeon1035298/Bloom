using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Bloom.Board.A2ui;

/// JSON Pointer paths into a data model. Empty segments collapse ("//a///b/" is "/a/b"), "~1" and "~0" unescape in one
/// pass, list indexes are plain decimals without leading zeros up to MaxListIndex, and the forbidden keys are refused
/// as segments. Reads treat a JSON null like an absent value; writes create missing objects and lists on the way.
internal static class A2uiPointer
{
    public static string Escape(string key) => key.Replace("~", "~0", StringComparison.Ordinal).Replace("/", "~1", StringComparison.Ordinal);

    /// The path's segments, unescaped; refuses forbidden segments.
    public static List<string> Parse(string path)
    {
        var segments = new List<string>();
        foreach (var raw in path.Split('/'))
        {
            if (raw.Length == 0) continue;
            string segment = Unescape(raw);
            if (A2uiJson.IsForbiddenKey(segment))
            {
                throw new A2uiException(A2uiErrorKind.Data, $"Forbidden path segment '{segment}' in '{path}'.");
            }
            segments.Add(segment);
        }
        return segments;
    }

    /// The normal absolute form of a path: "/" for the root, otherwise "/a/b" without empty segments.
    public static string Normalize(string path)
    {
        var segments = Parse(path);
        if (segments.Count == 0) return "/";
        var text = new StringBuilder();
        foreach (var segment in segments) text.Append('/').Append(Escape(segment));
        return text.ToString();
    }

    private static string Unescape(string segment)
    {
        if (!segment.Contains('~', StringComparison.Ordinal)) return segment;
        var text = new StringBuilder(segment.Length);
        for (int i = 0; i < segment.Length; i++)
        {
            if (segment[i] == '~' && i + 1 < segment.Length && (segment[i + 1] == '0' || segment[i + 1] == '1'))
            {
                text.Append(segment[i + 1] == '0' ? '~' : '/');
                i++;
            }
            else
            {
                text.Append(segment[i]);
            }
        }
        return text.ToString();
    }

    /// A path read inside a scope: an absolute path stays as it is, "" and "." name the scope itself, anything else
    /// is appended to the scope's path.
    public static string Resolve(string? basePath, string path)
    {
        if (path.StartsWith('/')) return path;
        string root = string.IsNullOrEmpty(basePath) ? "" : basePath.TrimEnd('/');
        if (path.Length == 0 || path == ".") return root.Length == 0 ? "/" : root;
        return root + "/" + path;
    }

    /// A list index: digits without a leading zero; -1 when the segment is not one.
    public static long Index(string segment)
    {
        if (segment.Length == 0 || segment.Length > 18) return -1;
        if (segment.Length > 1 && segment[0] == '0') return -1;
        foreach (char c in segment)
        {
            if (c < '0' || c > '9') return -1;
        }
        return long.Parse(segment, CultureInfo.InvariantCulture);
    }

    /// The value at the path, or null when it is absent or JSON null.
    public static JsonNode? Get(JsonNode? root, string path) => Get(root, Parse(path));

    public static JsonNode? Get(JsonNode? root, IReadOnlyList<string> segments)
    {
        var node = root;
        foreach (var segment in segments)
        {
            switch (A2uiJson.KindOf(node))
            {
                case JsonValueKind.Object:
                    node = node!.AsObject().TryGetPropertyValue(segment, out var child) ? child : null;
                    break;
                case JsonValueKind.Array:
                    var list = node!.AsArray();
                    long index = Index(segment);
                    node = index >= 0 && index < list.Count ? list[(int)index] : null;
                    break;
                default:
                    return null;
            }
            if (node is null) return null;
        }
        return node;
    }

    /// Writes `value` at the path into `root` and returns the root, which is a new node when the root itself was
    /// replaced or created. A null value removes the key (or empties the list slot). `value` is stored as given:
    /// callers pass a copy they own.
    public static JsonNode? Set(JsonNode? root, string path, JsonNode? value)
    {
        var segments = Parse(path);
        if (segments.Count == 0) return value ?? new JsonObject();
        if (value is null && Get(root, segments) is null && !HasKey(root, segments)) return root;
        if (root is null) root = Container(segments[0]);
        var kind = A2uiJson.KindOf(root);
        if (kind != JsonValueKind.Object && kind != JsonValueKind.Array)
        {
            throw new A2uiException(A2uiErrorKind.Data, $"Cannot set path '{path}': the root is a primitive value.");
        }
        var node = root;
        for (int i = 0; i < segments.Count; i++)
        {
            string segment = segments[i];
            bool last = i == segments.Count - 1;
            if (node is JsonArray list)
            {
                long index = Index(segment);
                if (index < 0) throw new A2uiException(A2uiErrorKind.Data, $"Cannot use non-numeric segment '{segment}' on an array in '{path}'.");
                if (index > A2uiLimits.MaxListIndex)
                {
                    throw new A2uiException(A2uiErrorKind.Data, $"Cannot set path '{path}': list index {index} is past the limit of {A2uiLimits.MaxListIndex}.");
                }
                int at = (int)index;
                if (last)
                {
                    if (value is null)
                    {
                        if (at < list.Count) list[at] = null;
                        return root;
                    }
                    while (list.Count <= at) list.Add(null);
                    list[at] = value;
                    return root;
                }
                while (list.Count <= at) list.Add(null);
                node = Step(list[at], segments[i + 1], path, segment, n => list[at] = n);
            }
            else
            {
                var obj = (JsonObject)node!;
                if (last)
                {
                    if (value is null) obj.Remove(segment);
                    else obj[segment] = value;
                    return root;
                }
                obj.TryGetPropertyValue(segment, out var child);
                node = Step(child, segments[i + 1], path, segment, n => obj[segment] = n);
            }
        }
        return root;
    }

    /// The container to walk into next: the existing object or list, or a new one when the slot is empty.
    private static JsonNode Step(JsonNode? child, string next, string path, string segment, Action<JsonNode> store)
    {
        switch (A2uiJson.KindOf(child))
        {
            case JsonValueKind.Object:
            case JsonValueKind.Array:
                return child!;
            case JsonValueKind.Null:
            case JsonValueKind.Undefined:
                var created = Container(next);
                store(created);
                return created;
            default:
                throw new A2uiException(A2uiErrorKind.Data, $"Cannot set path '{path}': segment '{segment}' is a primitive value.");
        }
    }

    private static JsonNode Container(string next) => Index(next) >= 0 ? new JsonArray() : new JsonObject();

    /// Whether the last segment names a key that exists (even holding null), so removing it changes the model.
    private static bool HasKey(JsonNode? root, List<string> segments)
    {
        var parent = Get(root, segments.GetRange(0, segments.Count - 1));
        return parent is JsonObject obj && obj.ContainsKey(segments[^1]);
    }
}
