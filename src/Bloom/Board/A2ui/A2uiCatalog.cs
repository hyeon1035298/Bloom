using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Bloom.Board.A2ui;

/// One catalog as a renderer uses it: its id, protocol version, component schemas and functions, read from the
/// catalog JSON. Loading checks the protocol's catalog rules that matter to a renderer: the allowed top-level keys,
/// identifier names, and `$ref` targets (inside the catalog, or one of the common types by name). Nothing is fetched.
internal sealed class A2uiCatalog
{
    private static readonly HashSet<string> TopLevelKeys = new(StringComparer.Ordinal)
    {
        "$schema", "$id", "protocolVersion", "title", "description", "catalogId", "instructions", "metadata", "components", "functions", "$defs",
    };

    /// The common types a catalog may point at as common_types.json#/$defs/<name>.
    public static readonly HashSet<string> CommonTypes = new(StringComparer.Ordinal)
    {
        "ComponentId", "Child", "ChildList", "DynamicString", "DynamicNumber", "DynamicBoolean", "DynamicStringList", "DynamicValue",
        "AccessibilityAttributes", "CheckRule", "Checkable", "Action", "DataBinding", "FunctionCall",
    };

    public const string CommonPrefix = "common_types.json#/$defs/";

    /// The basic catalog's id (Catalogs\basic-v1.catalog.json).
    public const string BasicId = "https://a2ui.org/specification/v1_0/catalogs/basic/catalog.json";

    /// The board catalog's id (Catalogs\bloom-board-v1.catalog.json).
    public const string BoardId = "urn:bloom:board:catalog:v1";

    private A2uiCatalog(string id, string protocolVersion, JsonObject json, Dictionary<string, JsonObject> components, Dictionary<string, A2uiFunctionInfo> functions)
    {
        Id = id;
        ProtocolVersion = protocolVersion;
        Json = json;
        Components = components;
        Functions = functions;
    }

    public string Id { get; }

    /// "1.0" for the catalogs this renderer speaks; a catalog without the key is "0.9" (the protocol's default).
    public string ProtocolVersion { get; }

    /// The catalog as loaded (callers do not change it).
    public JsonObject Json { get; }

    public IReadOnlyDictionary<string, JsonObject> Components { get; }

    public IReadOnlyDictionary<string, A2uiFunctionInfo> Functions { get; }

    /// The built-in basic catalog (A2UI basic v1).
    public static A2uiCatalog Basic() => Load(A2uiResources.Read(A2uiResources.BasicCatalog));

    /// The built-in board catalog (urn:bloom:board:catalog:v1).
    public static A2uiCatalog Board() => Load(A2uiResources.Read(A2uiResources.BoardCatalog));

    /// Reads a catalog; refuses one that breaks the rules above with a catalog error.
    public static A2uiCatalog Load(JsonObject json)
    {
        foreach (var (key, _) in json)
        {
            if (!TopLevelKeys.Contains(key)) throw Error($"A catalog may not have the top-level key '{key}'.");
        }
        string? id = A2uiJson.AsString(json["catalogId"]) ?? A2uiJson.AsString(json["$id"]);
        if (string.IsNullOrEmpty(id)) throw Error("A catalog needs a catalogId.");
        string version = A2uiJson.AsString(json["protocolVersion"]) ?? "0.9";
        var components = new Dictionary<string, JsonObject>(StringComparer.Ordinal);
        if (json["components"] is JsonObject componentMap)
        {
            foreach (var (name, schema) in componentMap)
            {
                if (!A2uiNames.IsIdentifier(name) || name == "Surface") throw Error($"'{name}' is not a valid component name in catalog '{id}'.");
                components[name] = schema as JsonObject ?? throw Error($"Component '{name}' in catalog '{id}' needs a schema object.");
            }
        }
        var functions = new Dictionary<string, A2uiFunctionInfo>(StringComparer.Ordinal);
        if (json["functions"] is JsonObject functionMap)
        {
            foreach (var (name, node) in functionMap)
            {
                if (!A2uiNames.IsIdentifier(name)) throw Error($"'{name}' is not a valid function name in catalog '{id}'.");
                var schema = node as JsonObject ?? throw Error($"Function '{name}' in catalog '{id}' needs a schema object.");
                bool activation = A2uiJson.KindOf(schema["requiresUserActivation"]) == JsonValueKind.True;
                functions[name] = new A2uiFunctionInfo(name, A2uiJson.AsString(schema["returnType"]) ?? "any",
                    A2uiJson.AsString(schema["allowedCallers"]) ?? "rendererOnly", activation, schema["properties"]?["args"] as JsonObject);
            }
        }
        var catalog = new A2uiCatalog(id, version, json, components, functions);
        catalog.CheckRefs(json);
        return catalog;
    }

    private static A2uiException Error(string message) => new(A2uiErrorKind.Catalog, message);

    private void CheckRefs(JsonNode? node)
    {
        if (node is JsonArray list)
        {
            foreach (var item in list) CheckRefs(item);
            return;
        }
        if (node is not JsonObject obj) return;
        foreach (var (key, value) in obj)
        {
            if (key == "$ref")
            {
                string target = A2uiJson.AsString(value) ?? throw Error($"A $ref in catalog '{Id}' is not a string.");
                if (target.StartsWith(CommonPrefix, StringComparison.Ordinal))
                {
                    if (!CommonTypes.Contains(target[CommonPrefix.Length..])) throw Error($"Catalog '{Id}' points at '{target}', which is not a common type a catalog may use.");
                }
                else if (!target.StartsWith('#') || Resolve(target) is null)
                {
                    throw Error($"Catalog '{Id}' points at '{target}', which is outside the catalog or missing. Remote references are not fetched.");
                }
            }
            else
            {
                CheckRefs(value);
            }
        }
    }

    /// The schema a local reference ("#/$defs/Weight", "#/components/Text") points at, or null.
    public JsonObject? Resolve(string target)
    {
        if (!target.StartsWith('#')) return null;
        JsonNode? node = Json;
        foreach (var segment in target[1..].Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            string key = segment.Replace("~1", "/", StringComparison.Ordinal).Replace("~0", "~", StringComparison.Ordinal);
            node = node is JsonObject obj && obj.TryGetPropertyValue(key, out var child) ? child : null;
            if (node is null) return null;
        }
        return node as JsonObject;
    }
}
