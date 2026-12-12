using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Bloom.Board.A2ui;

/// The nodes to draw for a surface, built from its flat component list and data model: children by id from "root",
/// list templates expanded once per item with the item as the data scope, every property resolved by the kind its
/// catalog schema gives it, checks evaluated and actions resolved. A structural failure (a cycle, nesting past
/// MaxTreeDepth, a template past MaxTemplateItems, more than MaxTreeNodes nodes) leaves no root and sets Error; a
/// value that fails to resolve sets that node's Error and the rest of the tree still builds.
internal sealed class A2uiTree
{
    private static readonly HashSet<string> EnvelopeKeys = new(StringComparer.Ordinal) { "id", "component", "@catalogId", "@accessibility", "@metadata", "@checks" };

    private A2uiTree(A2uiNode? root, A2uiError? error, IReadOnlyList<A2uiNode> nodes)
    {
        Root = root;
        Error = error;
        Nodes = nodes;
    }

    /// The node of the "root" component; null for an empty surface or when Error is set.
    public A2uiNode? Root { get; }

    public A2uiError? Error { get; }

    /// Every node, parents before children.
    public IReadOnlyList<A2uiNode> Nodes { get; }

    public A2uiNode? Find(string id) => Nodes.FirstOrDefault(n => n.Id == id);

    /// The tree failure, else the first node error.
    public A2uiError? FirstError => Error ?? Nodes.FirstOrDefault(n => n.Error is not null)?.Error;

    /// A tree that shows nothing because of `error`.
    public static A2uiTree Failed(A2uiError error) => new(null, error, []);

    public static A2uiTree Build(string surfaceId, IReadOnlyList<JsonObject> components, JsonObject data, A2uiCatalog? surfaceCatalog,
        A2uiCatalogSet catalogs, CultureInfo? culture = null)
    {
        var builder = new Builder(surfaceId, components, data, surfaceCatalog, catalogs);
        var scope = new A2uiScope(data, catalogs, surfaceCatalog, Culture: culture);
        try
        {
            var root = builder.Node("root", scope, "", 1);
            return new A2uiTree(root, null, builder.Nodes);
        }
        catch (TreeLimit e)
        {
            return new A2uiTree(null, e.Error with { SurfaceId = surfaceId }, []);
        }
    }

    /// A failure that stops the whole tree.
    private sealed class TreeLimit(A2uiError error) : Exception(error.Message)
    {
        public A2uiError Error { get; } = error;
    }

    private sealed class Builder(string surfaceId, IReadOnlyList<JsonObject> components, JsonObject data, A2uiCatalog? surfaceCatalog, A2uiCatalogSet catalogs)
    {
        private readonly Dictionary<string, JsonObject> _byId = Index(components);
        private readonly HashSet<string> _path = new(StringComparer.Ordinal);

        public List<A2uiNode> Nodes { get; } = [];

        private static Dictionary<string, JsonObject> Index(IReadOnlyList<JsonObject> components)
        {
            var byId = new Dictionary<string, JsonObject>(StringComparer.Ordinal);
            foreach (var component in components)
            {
                if (A2uiJson.AsString(component["id"]) is { } id) byId[id] = component;
            }
            return byId;
        }

        private static TreeLimit Limit(A2uiErrorKind kind, string message) => new(new A2uiError(kind, message));

        /// The node for component `id` in `scope`; null when no component has that id.
        public A2uiNode? Node(string id, A2uiScope scope, string suffix, int depth)
        {
            if (!_byId.TryGetValue(id, out var component)) return null;
            if (depth > A2uiLimits.MaxTreeDepth) throw Limit(A2uiErrorKind.Recursion, $"Global recursion limit exceeded: the tree nests deeper than {A2uiLimits.MaxTreeDepth} at '{id}'.");
            if (_path.Contains(id)) throw Limit(A2uiErrorKind.Recursion, $"Component '{id}' contains itself.");
            if (Nodes.Count >= A2uiLimits.MaxTreeNodes) throw Limit(A2uiErrorKind.Validation, $"The surface resolves to more than {A2uiLimits.MaxTreeNodes} nodes.");

            string type = A2uiJson.AsString(component["component"]) ?? "";
            string? catalogId = A2uiJson.AsString(component["@catalogId"]);
            var catalog = catalogId is null ? surfaceCatalog : catalogs.Find(catalogId);
            var node = new NodeParts(id + suffix);
            Nodes.Add(null!);
            int slot = Nodes.Count - 1;
            _path.Add(id);
            if (catalog is null || !catalog.Components.TryGetValue(type, out var schema))
            {
                node.Error = new A2uiError(A2uiErrorKind.Catalog, $"Component '{id}' of type '{type}' has no catalog that defines it.", surfaceId);
            }
            else
            {
                foreach (var (key, raw) in component)
                {
                    if (EnvelopeKeys.Contains(key)) continue;
                    string name = A2uiBinding.Unescape(key);
                    try
                    {
                        var value = Value(raw, A2uiSchema.PropertySchema(schema, key, catalog), catalog, name, scope, suffix, depth, node);
                        if (!ReferenceEquals(value, Skip)) node.Props[name] = value;
                    }
                    catch (A2uiException e)
                    {
                        node.Error ??= e.Error with { SurfaceId = surfaceId, Path = "/" + A2uiPointer.Escape(name) };
                    }
                }
                Finish(type, catalog, node);
            }
            node.Validation = Checks(component["@checks"], scope, node);
            if (component["@accessibility"] is { } accessibility)
            {
                try
                {
                    node.Accessibility = A2uiBinding.Resolve(accessibility, scope) as JsonObject;
                }
                catch (A2uiException e)
                {
                    node.Error ??= e.Error with { SurfaceId = surfaceId, Path = "/@accessibility" };
                }
            }
            _path.Remove(id);
            var built = new A2uiNode
            {
                Id = node.Id,
                ComponentId = id,
                Type = type,
                CatalogId = catalog?.Id ?? "",
                Props = node.Props,
                Children = node.Children,
                Slots = node.Slots,
                Bindings = node.Bindings,
                Action = node.Action,
                Validation = node.Validation,
                Accessibility = node.Accessibility,
                DataScope = scope.Index is null ? null : scope.Path,
                Error = node.Error,
            };
            Nodes[slot] = built;
            return built;
        }

        /// Marks a property that went into Children, Slots or Action rather than Props.
        private static readonly JsonValue Skip = JsonValue.Create("skip");

        private JsonNode? Value(JsonNode? raw, JsonObject? schema, A2uiCatalog catalog, string path, A2uiScope scope, string suffix, int depth, NodeParts node)
        {
            switch (A2uiSchema.CommonKind(schema, catalog))
            {
                case "Child":
                    if (A2uiJson.AsString(raw) is { } childId && Node(childId, scope, suffix, depth + 1) is { } child) node.Slots[path] = child;
                    return Skip;
                case "ChildList":
                    Expand(raw, scope, suffix, depth, node.Children);
                    return Skip;
                case "Action":
                    node.Action = A2uiAction.Resolve(raw, scope with { UserActivation = true }, surfaceId, node.Id);
                    return Skip;
                case "DynamicString":
                    Bind(raw, path, scope, node);
                    return JsonValue.Create(A2uiJson.ToText(A2uiBinding.Resolve(raw, scope)));
                case "DynamicNumber":
                    Bind(raw, path, scope, node);
                    return A2uiFunctions.TryNumber(A2uiBinding.Resolve(raw, scope), out double number) && double.IsFinite(number) ? A2uiJson.Number(number) : null;
                case "DynamicBoolean":
                    Bind(raw, path, scope, node);
                    return JsonValue.Create(A2uiBinding.ToBool(A2uiBinding.Resolve(raw, scope)));
                case "DynamicStringList":
                    Bind(raw, path, scope, node);
                    var resolved = A2uiBinding.Resolve(raw, scope);
                    var strings = new JsonArray();
                    if (resolved is JsonArray list)
                    {
                        foreach (var item in list) strings.Add(A2uiJson.ToText(item));
                    }
                    else if (resolved is not null)
                    {
                        strings.Add(A2uiJson.ToText(resolved));
                    }
                    return strings;
            }
            bool dynamic = raw is JsonObject o && (o.ContainsKey("@path") || o.ContainsKey("@call"));
            if (!dynamic && raw is JsonArray array && schema?["items"] is JsonObject itemSchema)
            {
                var items = new JsonArray();
                for (int i = 0; i < array.Count; i++)
                {
                    var item = Value(array[i], itemSchema, catalog, path + "/" + i, scope, suffix, depth, node);
                    items.Add(ReferenceEquals(item, Skip) ? null : item);
                }
                return items;
            }
            if (!dynamic && raw is JsonObject obj && schema?["properties"] is JsonObject properties)
            {
                var result = new JsonObject();
                foreach (var (key, child) in obj)
                {
                    string name = A2uiBinding.Unescape(key);
                    var value = Value(child, properties[key] as JsonObject, catalog, path + "/" + A2uiPointer.Escape(name), scope, suffix, depth, node);
                    if (!ReferenceEquals(value, Skip)) result[name] = value;
                }
                return result;
            }
            Bind(raw, path, scope, node);
            return A2uiBinding.Resolve(raw, scope);
        }

        private static void Bind(JsonNode? raw, string path, A2uiScope scope, NodeParts node)
        {
            if (raw is JsonObject binding && A2uiJson.AsString(binding["@path"]) is { } dataPath)
            {
                node.Bindings[path] = A2uiPointer.Normalize(scope.Absolute(dataPath));
            }
        }

        /// The children of a ChildList: the listed ids, or one copy of the template per item of the bound list.
        private void Expand(JsonNode? raw, A2uiScope scope, string suffix, int depth, List<A2uiNode> children)
        {
            if (raw is JsonArray ids)
            {
                foreach (var idNode in ids)
                {
                    if (A2uiJson.AsString(idNode) is { } id && Node(id, scope, suffix, depth + 1) is { } child) children.Add(child);
                }
                return;
            }
            if (raw is not JsonObject template || A2uiJson.AsString(template["componentId"]) is not { } componentId || A2uiJson.AsString(template["path"]) is not { } path)
            {
                return;
            }
            string listPath = A2uiPointer.Normalize(scope.Absolute(path));
            var items = A2uiPointer.Get(data, listPath) switch
            {
                JsonArray list => list.Select((_, i) => i.ToString(CultureInfo.InvariantCulture)).ToList(),
                JsonObject map => map.Select(e => A2uiPointer.Escape(e.Key)).ToList(),
                _ => [],
            };
            if (items.Count > A2uiLimits.MaxTemplateItems)
            {
                throw Limit(A2uiErrorKind.Validation, $"The list at '{listPath}' has {items.Count} items; a template shows at most {A2uiLimits.MaxTemplateItems}.");
            }
            string prefix = listPath == "/" ? "" : listPath;
            for (int i = 0; i < items.Count; i++)
            {
                var itemScope = scope with { Path = prefix + "/" + items[i], Index = i };
                if (Node(componentId, itemScope, suffix + "_" + i.ToString(CultureInfo.InvariantCulture), depth + 1) is { } child) children.Add(child);
            }
        }

        /// What only some components need after their properties resolve: media URLs pass the URL rules, a
        /// Progress value stays within 0 to 100, a ColorSwatch's hex is normal and pressing it copies the hex.
        private void Finish(string type, A2uiCatalog catalog, NodeParts node)
        {
            if (type is "Image" or "Video" or "AudioPlayer")
            {
                foreach (var key in new[] { "url", "posterUrl" })
                {
                    if (A2uiJson.AsString(node.Props[key]) is not { Length: > 0 } url) continue;
                    string? safe = A2uiUrls.Media(url);
                    node.Props[key] = safe;
                    if (safe is null)
                    {
                        node.Error ??= new A2uiError(A2uiErrorKind.Validation,
                            $"The {key} of {type} '{node.Id}' is not allowed: media loads only from http, https, data or relative URLs.", surfaceId, "/" + key);
                    }
                }
            }
            if (catalog.Id != A2uiCatalog.BoardId) return;
            if (type == "Progress")
            {
                // the value is handed on as a percent, so a renderer never sees max
                double value = A2uiJson.TryNumber(node.Props["value"], out double v) && double.IsFinite(v) ? v : 0;
                if (node.Props.Remove("max", out var maxNode) && A2uiJson.TryNumber(maxNode, out double max) && double.IsFinite(max))
                {
                    value = max > 0 ? value / max * 100 : 0;
                }
                node.Props["value"] = A2uiJson.Number(Math.Clamp(value, 0, 100));
            }
            else if (type == "ColorSwatch")
            {
                string? hex = A2uiFunctions.NormalizeHex(A2uiJson.AsString(node.Props["hex"]));
                node.Props["hex"] = hex;
                if (hex is null)
                {
                    node.Error ??= new A2uiError(A2uiErrorKind.Validation, $"ColorSwatch '{node.Id}' needs a hex colour such as #3366FF.", surfaceId, "/hex");
                }
                else
                {
                    node.Action ??= new A2uiNodeAction(A2uiActionKind.CopyText) { Text = hex };
                }
            }
        }

        private A2uiValidation Checks(JsonNode? rules, A2uiScope scope, NodeParts node)
        {
            if (rules is not JsonArray list || list.Count == 0) return A2uiValidation.Valid;
            bool valid = true;
            var errors = new List<string>();
            var results = new JsonArray();
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] is not JsonObject rule) continue;
                try
                {
                    var condition = rule["condition"];
                    var result = A2uiBinding.ToValidationResult(A2uiBinding.Resolve(condition, scope));
                    if (A2uiJson.KindOf(result["valid"]) == JsonValueKind.True) continue;
                    string severity = A2uiJson.AsString(result["severity"]) ?? "error";
                    string? own = A2uiJson.AsString(result["message"]);
                    string? ruleMessage = rule.ContainsKey("message") ? A2uiJson.ToText(A2uiBinding.Resolve(rule["message"], scope)) : null;
                    // a check bound to a stored ValidationResult keeps that result's message; an evaluated one takes the rule's
                    bool bound = condition is JsonObject c && c.ContainsKey("@path");
                    string? message = bound && own is not null ? own : ruleMessage ?? own;
                    var failed = new JsonObject { ["valid"] = false };
                    if (result["code"] is { } code) failed["code"] = code.DeepClone();
                    if (message is not null) failed["message"] = message;
                    failed["severity"] = severity;
                    results.Add(failed);
                    if (severity == "error")
                    {
                        valid = false;
                        if (message is not null) errors.Add(message);
                    }
                }
                catch (A2uiException e)
                {
                    node.Error ??= e.Error with { SurfaceId = surfaceId, Path = "/@checks/" + i.ToString(CultureInfo.InvariantCulture) };
                }
            }
            return new A2uiValidation(valid, errors, results);
        }
    }

    /// A node's parts while it is being built.
    private sealed class NodeParts(string id)
    {
        public string Id { get; } = id;

        public JsonObject Props { get; } = [];

        public List<A2uiNode> Children { get; } = [];

        public Dictionary<string, A2uiNode> Slots { get; } = new(StringComparer.Ordinal);

        public Dictionary<string, string> Bindings { get; } = new(StringComparer.Ordinal);

        public A2uiNodeAction? Action { get; set; }

        public A2uiValidation Validation { get; set; } = A2uiValidation.Valid;

        public JsonObject? Accessibility { get; set; }

        public A2uiError? Error { get; set; }
    }
}
