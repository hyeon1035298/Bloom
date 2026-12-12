using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Bloom.Board.A2ui;

/// Checks wire values (component properties, function arguments) against catalog schemas. It reads the JSON Schema
/// keywords catalogs use (type, const, enum, properties, required, additionalProperties, unevaluatedProperties, items,
/// minItems, maxItems, minimum, maximum, allOf, anyOf, oneOf, local $ref) and knows the common types by name, so a
/// DynamicString is a string, a {"@path"} binding or a {"@call"} function call, and every call names a function its
/// catalog declares with arguments that fit. `format`, `if`/`then` and `pattern` are annotations here.
/// The first failure is thrown with a JSON Pointer to the value that failed.
internal sealed class A2uiSchema(A2uiCatalogSet catalogs, A2uiCatalog? surfaceCatalog, bool strict)
{
    /// The system function every surface has; it belongs to no catalog.
    public const string IndexFunction = "@index";

    private static A2uiException Invalid(string message, string path) => new(A2uiErrorKind.Validation, message, path);

    /// The property a path ends in, quoted, for messages ("'phrase'"); "The value" at the top.
    private static string Name(string path)
    {
        string last = path[(path.LastIndexOf('/') + 1)..];
        return last.Length == 0 ? "The value" : "'" + last.Replace("~1", "/", StringComparison.Ordinal).Replace("~0", "~", StringComparison.Ordinal) + "'";
    }

    /// The schema of property `key` in a component schema, looked up through allOf and local references.
    public static JsonObject? PropertySchema(JsonObject schema, string key, A2uiCatalog catalog, int depth = 0)
    {
        if (depth > 8) return null;
        if (schema["properties"]?[key] is JsonObject found) return found;
        if (A2uiJson.AsString(schema["$ref"]) is { } target && catalog.Resolve(target) is { } resolved && PropertySchema(resolved, key, catalog, depth + 1) is { } viaRef)
        {
            return viaRef;
        }
        if (schema["allOf"] is JsonArray allOf)
        {
            foreach (var branch in allOf.OfType<JsonObject>())
            {
                if (PropertySchema(branch, key, catalog, depth + 1) is { } inBranch) return inBranch;
            }
        }
        return null;
    }

    /// The common type a property schema stands for (directly, through a local reference or an allOf), or null.
    public static string? CommonKind(JsonObject? schema, A2uiCatalog catalog, int depth = 0)
    {
        if (schema is null || depth > 8) return null;
        if (A2uiJson.AsString(schema["$ref"]) is { } target)
        {
            if (target.StartsWith(A2uiCatalog.CommonPrefix, StringComparison.Ordinal)) return target[A2uiCatalog.CommonPrefix.Length..];
            return CommonKind(catalog.Resolve(target), catalog, depth + 1);
        }
        if (schema["allOf"] is JsonArray allOf)
        {
            foreach (var branch in allOf.OfType<JsonObject>())
            {
                if (CommonKind(branch, catalog, depth + 1) is { } kind) return kind;
            }
        }
        return null;
    }

    /// Whether `key` is a reserved single-@ key ("@if", "@"); "@@x" is an escaped literal key.
    public static bool IsReservedKey(string key) => key.StartsWith('@') && (key.Length == 1 || key[1] != '@');

    /// Refuses unknown reserved keys anywhere in a property value; a {"@path"} or {"@call"} object must be only that.
    public static void CheckReservedKeys(JsonNode? value, string path)
    {
        if (value is JsonArray list)
        {
            for (int i = 0; i < list.Count; i++) CheckReservedKeys(list[i], path + "/" + i);
            return;
        }
        if (value is not JsonObject obj) return;
        if (obj.ContainsKey("@path"))
        {
            if (obj.Count != 1) throw Invalid("A data binding holds only \"@path\".", path);
            return;
        }
        if (obj.ContainsKey("@call"))
        {
            foreach (var (key, arg) in obj)
            {
                if (key is not ("@call" or "catalogId" or "args")) throw Invalid($"A function call may not have the key '{key}'.", path + "/" + A2uiPointer.Escape(key));
            }
            if (obj["args"] is JsonObject args)
            {
                foreach (var (key, arg) in args) CheckReservedKeys(arg, path + "/args/" + A2uiPointer.Escape(key));
            }
            return;
        }
        foreach (var (key, child) in obj)
        {
            string at = path + "/" + A2uiPointer.Escape(key);
            if (IsReservedKey(key)) throw Invalid($"The key '{key}' is reserved; write '@{key}' for a literal key.", at);
            CheckReservedKeys(child, at);
        }
    }

    private string? _componentPath;

    /// Checks a component's properties against its type's schema, then every function call among them, also those
    /// under a schema that does not name a call type (a plain list of values).
    public void CheckComponent(JsonObject props, JsonObject schema, A2uiCatalog catalog, string path)
    {
        _componentPath = path;
        Check(props, schema, catalog, path);
        foreach (var (key, value) in props) CheckCalls(value, path + "/" + A2uiPointer.Escape(key));
    }

    private void CheckCalls(JsonNode? value, string path)
    {
        if (value is JsonArray list)
        {
            for (int i = 0; i < list.Count; i++) CheckCalls(list[i], path + "/" + i);
            return;
        }
        if (value is not JsonObject obj) return;
        if (obj.ContainsKey("@call")) CheckCall(obj, path);
        foreach (var (key, child) in obj) CheckCalls(child, path + "/" + A2uiPointer.Escape(key));
    }

    /// Checks a value against a schema of `catalog`.
    public void Check(JsonNode? value, JsonNode? schemaNode, A2uiCatalog catalog, string path)
    {
        if (schemaNode is null) return;
        if (A2uiJson.KindOf(schemaNode) == JsonValueKind.False) throw Invalid("No value is allowed here.", path);
        if (schemaNode is not JsonObject schema) return;

        if (A2uiJson.AsString(schema["$ref"]) is { } target)
        {
            if (target.StartsWith(A2uiCatalog.CommonPrefix, StringComparison.Ordinal)) CheckCommon(value, target[A2uiCatalog.CommonPrefix.Length..], path);
            else Check(value, catalog.Resolve(target), catalog, path);
        }
        if (schema["allOf"] is JsonArray allOf)
        {
            foreach (var branch in allOf) Check(value, branch, catalog, path);
        }
        if (schema["anyOf"] is JsonArray anyOf) CheckAny(value, anyOf, catalog, path);
        if (schema["oneOf"] is JsonArray oneOf) CheckAny(value, oneOf, catalog, path);
        if (schema.TryGetPropertyValue("const", out var constant) && !A2uiJson.DeepEquals(value, constant))
        {
            throw Invalid($"{Name(path)} must be {A2uiJson.ToJsonText(constant)}.", path);
        }
        if (schema["enum"] is JsonArray options && !options.Any(o => A2uiJson.DeepEquals(o, value)))
        {
            throw Invalid($"{Name(path)} must be one of {A2uiJson.ToJsonText(options)}.", path);
        }
        if (schema["type"] is { } type) CheckType(value, type, path);
        switch (A2uiJson.KindOf(value))
        {
            case JsonValueKind.Number:
                A2uiJson.TryNumber(value, out double number);
                if (A2uiJson.TryNumber(schema["minimum"], out double min) && number < min) throw Invalid($"{Name(path)} must be at least {A2uiJson.NumberText(min)}.", path);
                if (A2uiJson.TryNumber(schema["maximum"], out double max) && number > max) throw Invalid($"{Name(path)} must be at most {A2uiJson.NumberText(max)}.", path);
                break;
            case JsonValueKind.Array:
                var list = value!.AsArray();
                if (A2uiJson.TryNumber(schema["minItems"], out double minItems) && list.Count < minItems) throw Invalid($"{Name(path)} needs at least {A2uiJson.NumberText(minItems)} items.", path);
                if (A2uiJson.TryNumber(schema["maxItems"], out double maxItems) && list.Count > maxItems) throw Invalid($"{Name(path)} may hold at most {A2uiJson.NumberText(maxItems)} items.", path);
                if (schema["items"] is JsonObject items)
                {
                    for (int i = 0; i < list.Count; i++) Check(list[i], items, catalog, path + "/" + i);
                }
                break;
            case JsonValueKind.Object:
                CheckObject(value!.AsObject(), schema, catalog, path);
                break;
        }
    }

    private void CheckAny(JsonNode? value, JsonArray branches, A2uiCatalog catalog, string path)
    {
        A2uiException? best = null;
        foreach (var branch in branches)
        {
            try
            {
                Check(value, branch, catalog, path);
                return;
            }
            catch (A2uiException e) when (e.Error.Kind != A2uiErrorKind.Catalog)
            {
                // the failure that got deepest into the value names the real problem (a bad argument of a call)
                if (best is null || (e.Error.Path?.Length ?? 0) > (best.Error.Path?.Length ?? 0)) best = e;
            }
        }
        if (best is not null && (best.Error.Path?.Length ?? 0) > path.Length) throw best;
        throw Invalid($"{Name(path)} matches none of the allowed forms.", path);
    }

    private static void CheckType(JsonNode? value, JsonNode type, string path)
    {
        var names = type is JsonArray list ? list.Select(t => A2uiJson.AsString(t) ?? "").ToArray() : [A2uiJson.AsString(type) ?? ""];
        var kind = A2uiJson.KindOf(value);
        foreach (var name in names)
        {
            bool ok = name switch
            {
                "string" => kind == JsonValueKind.String,
                "number" => kind == JsonValueKind.Number,
                "integer" => A2uiJson.TryNumber(value, out double n) && n == Math.Floor(n),
                "boolean" => kind is JsonValueKind.True or JsonValueKind.False,
                "object" => kind == JsonValueKind.Object,
                "array" => kind == JsonValueKind.Array,
                "null" => kind is JsonValueKind.Null or JsonValueKind.Undefined,
                _ => true,
            };
            if (ok) return;
        }
        throw Invalid($"{Name(path)} must be of type {string.Join(" or ", names)}.", path);
    }

    private void CheckObject(JsonObject value, JsonObject schema, A2uiCatalog catalog, string path)
    {
        var properties = schema["properties"] as JsonObject;
        if (schema["required"] is JsonArray required)
        {
            foreach (var name in required)
            {
                string key = A2uiJson.AsString(name) ?? "";
                if (!value.ContainsKey(key)) throw Invalid($"Missing required property '{key}'.", path);
            }
        }
        if (properties is not null)
        {
            foreach (var (key, child) in value)
            {
                if (properties[key] is { } propertySchema) Check(child, propertySchema, catalog, path + "/" + A2uiPointer.Escape(key));
            }
        }
        var additional = schema["additionalProperties"];
        bool closed = A2uiJson.KindOf(schema["unevaluatedProperties"]) == JsonValueKind.False || A2uiJson.KindOf(additional) == JsonValueKind.False;
        if (!closed && additional is not JsonObject) return;
        var declared = new HashSet<string>(StringComparer.Ordinal);
        Declared(schema, catalog, declared, 0);
        // a component's own envelope keys never count against a closed component schema
        if (path == _componentPath) declared.Add("component");
        foreach (var (key, child) in value)
        {
            if (declared.Contains(key)) continue;
            string at = path + "/" + A2uiPointer.Escape(key);
            if (closed) throw Invalid($"Unknown property '{key}'.", at);
            Check(child, additional, catalog, at);
        }
    }

    /// The property names a schema declares, through allOf and local references (Checkable declares "@checks").
    private static void Declared(JsonObject schema, A2uiCatalog catalog, HashSet<string> names, int depth)
    {
        if (depth > 8) return;
        if (schema["properties"] is JsonObject properties)
        {
            foreach (var (key, _) in properties) names.Add(key);
        }
        if (A2uiJson.AsString(schema["$ref"]) is { } target)
        {
            if (target == A2uiCatalog.CommonPrefix + "Checkable") names.Add("@checks");
            else if (catalog.Resolve(target) is { } resolved) Declared(resolved, catalog, names, depth + 1);
        }
        if (schema["allOf"] is JsonArray allOf)
        {
            foreach (var branch in allOf.OfType<JsonObject>()) Declared(branch, catalog, names, depth + 1);
        }
    }

    /// Checks a value against one of the common types.
    public void CheckCommon(JsonNode? value, string type, string path)
    {
        var kind = A2uiJson.KindOf(value);
        switch (type)
        {
            case "ComponentId":
            case "Child":
                if (kind != JsonValueKind.String) throw Invalid("Expected a component id.", path);
                return;
            case "ChildList":
                CheckChildList(value, path);
                return;
            case "DataBinding":
                if (value is not JsonObject binding || A2uiJson.AsString(binding["@path"]) is null) throw Invalid("Expected a data binding {\"@path\": ...}.", path);
                return;
            case "FunctionCall":
                CheckCall(value, path);
                return;
            case "Checkable":
                if (value is JsonObject owner && owner.TryGetPropertyValue("@checks", out var checks)) CheckRules(checks, path + "/@checks");
                return;
            case "CheckRule":
                CheckRule(value, path);
                return;
            case "Action":
                CheckAction(value, path);
                return;
            case "AccessibilityAttributes":
                CheckAccessibility(value, path);
                return;
        }
        if (value is JsonObject obj && obj.ContainsKey("@path"))
        {
            if (A2uiJson.AsString(obj["@path"]) is null) throw Invalid("A data binding's \"@path\" must be a string.", path);
            return;
        }
        if (value is JsonObject call && call.ContainsKey("@call"))
        {
            CheckCall(value, path);
            return;
        }
        bool ok = type switch
        {
            "DynamicString" => kind == JsonValueKind.String,
            "DynamicNumber" => kind == JsonValueKind.Number,
            "DynamicBoolean" => kind is JsonValueKind.True or JsonValueKind.False,
            "DynamicStringList" => value is JsonArray list && list.All(i => A2uiJson.KindOf(i) == JsonValueKind.String),
            _ => true,
        };
        if (!ok) throw Invalid($"{Name(path)} must be a {type[7..].ToLowerInvariant()} value, a data binding or a function call.", path);
    }

    private static void CheckChildList(JsonNode? value, string path)
    {
        if (value is JsonArray list)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (A2uiJson.KindOf(list[i]) != JsonValueKind.String) throw Invalid("Expected a component id.", path + "/" + i);
            }
            return;
        }
        if (value is JsonObject template && A2uiJson.AsString(template["componentId"]) is not null && A2uiJson.AsString(template["path"]) is not null)
        {
            foreach (var (key, _) in template)
            {
                if (key is not ("componentId" or "path")) throw Invalid($"A child template may not have the key '{key}'.", path + "/" + A2uiPointer.Escape(key));
            }
            return;
        }
        throw Invalid("Expected a list of component ids or a template {\"componentId\", \"path\"}.", path);
    }

    private void CheckRules(JsonNode? rules, string path)
    {
        if (rules is not JsonArray list) throw Invalid("\"@checks\" must be a list of check rules.", path);
        for (int i = 0; i < list.Count; i++) CheckRule(list[i], path + "/" + i);
    }

    private void CheckRule(JsonNode? value, string path)
    {
        if (value is not JsonObject rule || !rule.ContainsKey("condition")) throw Invalid("A check rule needs a condition.", path);
        foreach (var (key, child) in rule)
        {
            string at = path + "/" + A2uiPointer.Escape(key);
            if (key == "condition") CheckCommon(child, "DynamicValue", at);
            else if (key == "message") CheckCommon(child, "DynamicString", at);
            else throw Invalid($"A check rule may not have the key '{key}'.", at);
        }
    }

    private void CheckAccessibility(JsonNode? value, string path)
    {
        if (value is not JsonObject attributes) throw Invalid("\"@accessibility\" must be an object.", path);
        foreach (var (key, child) in attributes)
        {
            string at = path + "/" + A2uiPointer.Escape(key);
            switch (key)
            {
                case "label":
                case "description":
                    CheckCommon(child, "DynamicString", at);
                    break;
                case "hidden":
                    CheckCommon(child, "DynamicBoolean", at);
                    break;
                case "live":
                    if (A2uiJson.AsString(child) is not ("off" or "polite" or "assertive")) throw Invalid("\"live\" must be off, polite or assertive.", at);
                    break;
                default:
                    throw Invalid($"Unknown accessibility attribute '{key}'.", at);
            }
        }
    }

    /// An action: exactly one of an event {name, userMessage?, context?} or a function call.
    public void CheckAction(JsonNode? value, string path)
    {
        if (value is not JsonObject action || action.Count != 1 || !(action.ContainsKey("event") || action.ContainsKey("functionCall")))
        {
            throw Invalid("An action holds exactly one of \"event\" or \"functionCall\".", path);
        }
        if (action["functionCall"] is { } call)
        {
            CheckCall(call, path + "/functionCall");
            return;
        }
        if (action["event"] is not JsonObject ev) throw Invalid("An event action must be an object.", path + "/event");
        foreach (var (key, child) in ev)
        {
            string at = path + "/event/" + A2uiPointer.Escape(key);
            switch (key)
            {
                case "name":
                    if (A2uiJson.AsString(child) is not { Length: > 0 }) throw Invalid("An event needs a name.", at);
                    break;
                case "userMessage":
                    CheckCommon(child, "DynamicString", at);
                    break;
                case "context":
                    if (child is not JsonObject context) throw Invalid("An event's context must be an object.", at);
                    foreach (var (name, item) in context) CheckCommon(item, "DynamicValue", at + "/" + A2uiPointer.Escape(name));
                    break;
                default:
                    throw Invalid($"An event may not have the key '{key}'.", at);
            }
        }
        if (!ev.ContainsKey("name")) throw Invalid("An event needs a name.", path + "/event");
    }

    /// A function call {"@call", "catalogId"?, "args"?}: the catalog it names (or the surface's) declares the function,
    /// and the arguments fit its schema.
    public void CheckCall(JsonNode? value, string path)
    {
        if (value is not JsonObject call) throw Invalid("Expected a function call {\"@call\": ...}.", path);
        if (call["@call"] is not JsonValue nameNode || !nameNode.TryGetValue<string>(out var name)) throw Invalid("\"@call\" must be a string.", path + "/@call");
        var args = call["args"];
        if (args is not null && args is not JsonObject) throw Invalid("A function call's args must be an object.", path + "/args");
        if (name.StartsWith('@'))
        {
            if (name != IndexFunction) throw Invalid($"Unrecognized system function '{name}'.", path + "/@call");
            if (args is JsonObject indexArgs)
            {
                foreach (var (key, arg) in indexArgs)
                {
                    if (key != "offset") throw Invalid($"Unknown property '{key}' for '{IndexFunction}'.", path + "/args/" + A2uiPointer.Escape(key));
                    CheckCommon(arg, "DynamicNumber", path + "/args/offset");
                }
            }
            return;
        }
        if (!A2uiNames.IsIdentifier(name)) throw Invalid($"Function name '{name}' is not a valid UAX #31 identifier.", path + "/@call");
        var catalog = CatalogFor(call, name, path);
        if (!catalog.Functions.TryGetValue(name, out var info))
        {
            if (!strict) return;
            throw Invalid($"Unrecognized function '{name}' in catalog '{catalog.Id}'.", path + "/@call");
        }
        if (info.Args is null) return;
        if (args is null)
        {
            if (info.Args is not null && FunctionNeedsArgs(catalog, name)) throw Invalid($"Function '{name}' needs args.", path);
            return;
        }
        Check(args, info.Args, catalog, path + "/args");
    }

    private static bool FunctionNeedsArgs(A2uiCatalog catalog, string name) =>
        catalog.Json["functions"]?[name]?["required"] is JsonArray required && required.Any(r => A2uiJson.AsString(r) == "args");

    /// The catalog a call resolves to: its own catalogId, else the surface's default; neither is a catalog error.
    public A2uiCatalog CatalogFor(JsonObject call, string name, string path)
    {
        if (call.TryGetPropertyValue("catalogId", out var idNode))
        {
            string id = A2uiJson.AsString(idNode) ?? throw Invalid("A function call's catalogId must be a string.", path + "/catalogId");
            var named = catalogs.Find(id) ?? throw new A2uiException(A2uiErrorKind.Catalog, $"Catalog not found: {id}", path + "/catalogId");
            if (named.ProtocolVersion != A2uiLimits.ProtocolVersion)
            {
                throw new A2uiException(A2uiErrorKind.Catalog, $"Catalog '{id}' is for protocol version {named.ProtocolVersion}, not {A2uiLimits.ProtocolVersion}.", path + "/catalogId");
            }
            return named;
        }
        return surfaceCatalog ?? throw new A2uiException(A2uiErrorKind.Catalog,
            $"Function call '{name}' cannot be resolved: the surface has no default catalogId and the call names none.", path);
    }
}
