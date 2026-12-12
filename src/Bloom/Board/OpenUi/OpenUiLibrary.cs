using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Bloom.Board.OpenUi;

/// A LibrarySpec (spec/prompt.md, section 2), read once: each component's props in positional order (the key order
/// of its `properties` in `$defs`), required props and schema defaults, component slots, the bindable props its
/// signature prints as `$binding<...>`, the params of custom functions and actions, and Bloom's `traits`. Data
/// `$ref`s (action shapes and named types) are inlined into each prop's schema; component `$ref`s stay.
internal sealed partial class OpenUiLibrary
{
    private const string DefsPrefix = "#/$defs/";

    /// The `$defs` names every library treats as action shapes, besides its own `actions`.
    private static readonly string[] BuiltinActionDefs = ["ActionExpression", "OpenUrl", "ToAssistant"];

    /// Names a library must not use for a component, function or action (spec/language.md, section 1.3).
    private static readonly string[] ReservedNames = ["true", "false", "null", OpenUiBuiltins.QueryCall, OpenUiBuiltins.MutationCall];

    private readonly Dictionary<string, OpenUiComponentSpec> _components = new(StringComparer.Ordinal);
    private readonly Dictionary<string, OpenUiCallDef> _calls = new(StringComparer.Ordinal);

    private OpenUiLibrary()
    {
    }

    public string? Id { get; private init; }

    public string? Version { get; private init; }

    /// The root component of the entry rule, or null when only a `root` statement is an entry.
    public string? Root { get; private init; }

    public OpenUiTraits Traits { get; private init; } = OpenUiTraits.None;

    /// Component names in the schema's order, for hints.
    public IReadOnlyList<string> ComponentNames { get; private init; } = [];

    public OpenUiComponentSpec? Component(string name) => _components.TryGetValue(name, out var spec) ? spec : null;

    /// A built-in call or one of the library's functions and actions.
    public OpenUiCallDef? Call(string name) => _calls.TryGetValue(name, out var def) ? def : null;

    /// Whether a name is a library function (not a built-in).
    public bool IsLibraryFunction(string name) => _calls.TryGetValue(name, out var def) && !def.Builtin && def.Kind == OpenUiCallKind.Function;

    /// Whether a name is a library action (not a built-in).
    public bool IsLibraryAction(string name) => _calls.TryGetValue(name, out var def) && !def.Builtin && def.Kind == OpenUiCallKind.Action;

    /// The library's function and action names, for hints.
    public IEnumerable<string> CallNames => _calls.Keys;

    public static OpenUiLibrary Parse(string json) =>
        FromJson(JsonNode.Parse(json) as JsonObject ?? throw new FormatException("A LibrarySpec is a JSON object"));

    /// Reads a LibrarySpec. Throws FormatException when it is not well formed: no schema, a reserved or built-in name
    /// used for a component, function or action, or a root that is not a component.
    public static OpenUiLibrary FromJson(JsonObject spec)
    {
        var schema = spec["schema"] as JsonObject ?? throw new FormatException("A LibrarySpec needs a schema object");
        var defs = schema["$defs"] as JsonObject ?? [];
        var declared = (schema["properties"] as JsonObject)?.Select(p => p.Key).ToHashSet(StringComparer.Ordinal);
        var functions = schema["functions"] as JsonObject ?? [];
        var actions = schema["actions"] as JsonObject ?? [];
        var actionNames = BuiltinActionDefs.Concat(actions.Select(a => a.Key)).ToHashSet(StringComparer.Ordinal);

        // Action $defs and named prop types are data shapes, never components.
        var dataDefs = new Dictionary<string, JsonNode?>(StringComparer.Ordinal);
        foreach (var (name, body) in defs)
        {
            if (GeneratedName().IsMatch(name)) continue;
            bool isData = declared is not null ? !declared.Contains(name) : actionNames.Contains(name);
            if (isData) dataDefs[DefsPrefix + name] = body;
        }

        var library = new OpenUiLibrary
        {
            Id = Text(spec["id"]),
            Version = Text(spec["version"]),
            Root = Text(spec["root"]),
            Traits = OpenUiTraits.Read(spec["traits"] as JsonObject),
            ComponentNames = defs.Select(d => d.Key)
                .Where(n => !GeneratedName().IsMatch(n) && !dataDefs.ContainsKey(DefsPrefix + n)).ToArray(),
        };
        var signatures = spec["components"] as JsonObject ?? [];
        foreach (string name in library.ComponentNames)
        {
            CheckName(name, "component");
            var bindable = new HashSet<string>(StringComparer.Ordinal);
            if (Text((signatures[name] as JsonObject)?["signature"]) is { } signature)
            {
                foreach (Match m in BindingProp().Matches(signature)) bindable.Add(m.Groups[1].Value);
            }
            library._components[name] = new OpenUiComponentSpec(name, CompileParams(defs[name] as JsonObject, dataDefs), bindable);
        }
        foreach (var (name, def) in OpenUiBuiltins.Calls) library._calls[name] = def;
        foreach (var (name, node) in functions)
        {
            CheckName(name, "function");
            var paramsSchema = Inline((node as JsonObject)?["params"], dataDefs, []) as JsonObject;
            library._calls[name] = new OpenUiCallDef(OpenUiCallKind.Function, CompileParams(paramsSchema, dataDefs), false, false)
            {
                ParamsSchema = paramsSchema,
                Returns = Inline((node as JsonObject)?["returns"], dataDefs, []),
            };
        }
        foreach (var (name, node) in actions)
        {
            CheckName(name, "action");
            if (library._calls.ContainsKey(name)) throw new FormatException($"LibrarySpec: \"{name}\" is both a function and an action");
            var paramsSchema = Inline((node as JsonObject)?["params"], dataDefs, []) as JsonObject;
            library._calls[name] = new OpenUiCallDef(OpenUiCallKind.Action, CompileParams(paramsSchema, dataDefs), false, false) { ParamsSchema = paramsSchema };
        }
        foreach (string name in library._calls.Keys)
        {
            if (library._components.ContainsKey(name)) throw new FormatException($"LibrarySpec: \"{name}\" is both a component and a call");
        }
        if (library.Root is not null && !library._components.ContainsKey(library.Root))
        {
            throw new FormatException($"LibrarySpec: root \"{library.Root}\" is not a component");
        }
        return library;
    }

    private static void CheckName(string name, string what)
    {
        if (ReservedNames.Contains(name, StringComparer.Ordinal) || OpenUiBuiltins.IsBuiltinCall(name))
        {
            throw new FormatException($"LibrarySpec: the {what} \"{name}\" uses a reserved name");
        }
    }

    /// Props in the key order of `properties`, each with its required flag, default and inlined schema.
    private static OpenUiParam[] CompileParams(JsonObject? def, Dictionary<string, JsonNode?> dataDefs)
    {
        if (def?["properties"] is not JsonObject properties) return [];
        var required = (def["required"] as JsonArray)?.Select(r => Text(r)).OfType<string>().ToHashSet(StringComparer.Ordinal) ?? [];
        return properties.Select(p =>
        {
            var schema = Inline(p.Value, dataDefs, []);
            bool hasDefault = schema is JsonObject o && o.ContainsKey("default");
            var fallback = hasDefault ? OpenUiJson.FromJson(((JsonObject)schema!)["default"]) : OpenUiValue.Null;
            return new OpenUiParam(p.Key, required.Contains(p.Key), hasDefault, fallback, schema);
        }).ToArray();
    }

    /// A copy of a schema with each data `$ref` replaced by its body plus the keys beside the `$ref`. A type that
    /// refers to itself stays a `$ref` inside its own body, so inlining ends.
    private static JsonNode? Inline(JsonNode? node, Dictionary<string, JsonNode?> dataDefs, HashSet<string> inlining)
    {
        switch (node)
        {
            case JsonObject obj:
                if (Text(obj["$ref"]) is { } target && dataDefs.TryGetValue(target, out var body) && !inlining.Contains(target))
                {
                    var merged = Inline(body, dataDefs, [.. inlining, target]) as JsonObject ?? [];
                    foreach (var (key, value) in obj)
                    {
                        if (key != "$ref") merged[key] = value?.DeepClone();
                    }
                    return merged;
                }
                var copy = new JsonObject();
                foreach (var (key, value) in obj) copy[key] = Inline(value, dataDefs, inlining);
                return copy;
            case JsonArray array:
                var items = new JsonArray();
                foreach (var item in array) items.Add(Inline(item, dataDefs, inlining));
                return items;
            default:
                return node?.DeepClone();
        }
    }

    /// The hint an error carries: `Signature: Name(a*, b). * marks required`.
    public static string SignatureHint(string name, IReadOnlyList<OpenUiParam> ps) =>
        "Signature: " + name + "(" + string.Join(", ", ps.Select(p => p.Required ? p.Name + "*" : p.Name)) + "). * marks required";

    /// A typed signature for an error message, `Header(title*: string, variant: "a"|"b")`, in positional order so a
    /// model can fix swapped arguments.
    public static string Signature(string name, IReadOnlyList<OpenUiParam> ps) =>
        name + "(" + string.Join(", ", ps.Select(p => TypeOf(p.Schema) is { } type ? Marked(p) + ": " + type : Marked(p))) + ")";

    private static string Marked(OpenUiParam p) => p.Required ? p.Name + "*" : p.Name;

    /// The type a signature prints for a prop: a `$ref` name, the enum members, or the scalar type.
    private static string? TypeOf(JsonNode? schema)
    {
        if (schema is not JsonObject s) return null;
        if (Text(s["$ref"]) is { } target) return target[(target.LastIndexOf('/') + 1)..];
        if (s["enum"] is JsonArray members) return string.Join("|", members.Select(m => m?.ToJsonString() ?? "null"));
        if (s.TryGetPropertyValue("const", out var constant)) return constant?.ToJsonString() ?? "null";
        return Text(s["type"]) switch
        {
            "integer" => "number",
            { } type => type,
            null => null,
        };
    }

    private static string? Text(JsonNode? node) => node is JsonValue v && v.TryGetValue(out string? s) ? s : null;

    /// A signature's bindable prop: `value?: $binding<string>`.
    [GeneratedRegex(@"(\w+)\??: \$binding<", RegexOptions.CultureInvariant)]
    private static partial Regex BindingProp();

    /// The names zod gives untagged recursive types (__schema0); validation does not follow them.
    [GeneratedRegex(@"^__schema\d+$", RegexOptions.CultureInvariant)]
    private static partial Regex GeneratedName();
}
