using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

namespace Bloom.Board.A2ui;

/// Checks a surface's components as an agent sends them: each component on its own (id, type known to the catalog it
/// resolves to, envelope keys, properties against the type's schema, every function call known and its arguments
/// fitting), and the whole list as a tree (a "root", no reference to a missing id, nothing unreachable, no cycle).
/// Unknown components and functions are refused; nothing is guessed.
internal static class A2uiValidator
{
    private static readonly HashSet<string> EnvelopeKeys = new(StringComparer.Ordinal) { "@catalogId", "@accessibility", "@metadata", "@checks" };

    private static A2uiException Invalid(string message, string path) => new(A2uiErrorKind.Validation, message, path);

    /// Checks one component; `path` points at it in the agent's messages.
    public static void CheckComponent(JsonNode? node, A2uiCatalogSet catalogs, A2uiCatalog? surfaceCatalog, bool strict, string path)
    {
        if (node is not JsonObject component) throw Invalid("A component must be an object.", path);
        string id = A2uiJson.AsString(component["id"]) ?? throw Invalid("A component needs a string id.", path + "/id");
        if (!A2uiNames.IsIdentifier(id)) throw Invalid($"Component id '{id}' is not a valid UAX #31 identifier.", path + "/id");
        string type = A2uiJson.AsString(component["component"]) ?? throw Invalid($"Component '{id}' needs a string \"component\" type.", path + "/component");
        foreach (var (key, _) in component)
        {
            if (A2uiSchema.IsReservedKey(key) && !EnvelopeKeys.Contains(key)) throw Invalid($"Component '{id}' has the unknown reserved key '{key}'.", path + "/" + A2uiPointer.Escape(key));
        }
        var catalog = CatalogOf(component, id, catalogs, surfaceCatalog, path);
        if (!catalog.Components.TryGetValue(type, out var schema)) throw Invalid($"Unknown component '{type}' in catalog '{catalog.Id}'.", path + "/component");
        var checker = new A2uiSchema(catalogs, surfaceCatalog, strict);
        if (component.TryGetPropertyValue("@metadata", out var metadata)) CheckMetadata(metadata, path + "/@metadata");
        if (component.TryGetPropertyValue("@accessibility", out var accessibility)) checker.CheckCommon(accessibility, "AccessibilityAttributes", path + "/@accessibility");
        checker.CheckCommon(component, "Checkable", path);
        var props = new JsonObject();
        foreach (var (key, value) in component)
        {
            if (key == "id" || EnvelopeKeys.Contains(key)) continue;
            A2uiSchema.CheckReservedKeys(value, path + "/" + A2uiPointer.Escape(key));
            props[key] = A2uiJson.Clone(value);
        }
        if (component.ContainsKey("@checks")) props["@checks"] = A2uiJson.Clone(component["@checks"]);
        checker.CheckComponent(props, schema, catalog, path);
    }

    /// The catalog a component resolves to: its @catalogId, else the surface's default; neither is a catalog error.
    public static A2uiCatalog CatalogOf(JsonObject component, string id, A2uiCatalogSet catalogs, A2uiCatalog? surfaceCatalog, string path)
    {
        if (component.TryGetPropertyValue("@catalogId", out var idNode))
        {
            string catalogId = A2uiJson.AsString(idNode) ?? throw Invalid($"Component '{id}' has a @catalogId that is not a string.", path + "/@catalogId");
            var named = catalogs.Find(catalogId) ?? throw new A2uiException(A2uiErrorKind.Catalog, $"Catalog not found: {catalogId}", path + "/@catalogId");
            if (named.ProtocolVersion != A2uiLimits.ProtocolVersion)
            {
                throw new A2uiException(A2uiErrorKind.Catalog, $"Catalog '{catalogId}' is for protocol version {named.ProtocolVersion}, not {A2uiLimits.ProtocolVersion}.", path + "/@catalogId");
            }
            return named;
        }
        return surfaceCatalog ?? throw new A2uiException(A2uiErrorKind.Catalog,
            $"Component '{id}' cannot be resolved: the surface has no default catalogId and the component names none.", path);
    }

    /// Metadata holds only "extensions", whose keys are identifiers.
    public static void CheckMetadata(JsonNode? metadata, string path)
    {
        if (metadata is not JsonObject obj) throw Invalid("Metadata must be an object.", path);
        foreach (var (key, value) in obj)
        {
            if (key != "extensions") throw Invalid($"Metadata holds only \"extensions\", not '{key}'.", path + "/" + A2uiPointer.Escape(key));
            if (value is not JsonObject extensions) throw Invalid("Metadata extensions must be an object.", path + "/extensions");
            foreach (var (name, _) in extensions)
            {
                if (!A2uiNames.IsIdentifier(name)) throw Invalid($"Extension key '{name}' is not a valid UAX #31 identifier.", path + "/extensions/" + A2uiPointer.Escape(name));
            }
        }
    }

    /// Checks the component list as a tree. A cycle is always refused; in strict mode a non-empty list also needs
    /// "root", every referenced id, and every component reachable from root. `pathOf` gives a component's location.
    public static void CheckTopology(IReadOnlyList<JsonObject> components, A2uiCatalogSet catalogs, A2uiCatalog? surfaceCatalog, bool strict, Func<string, string> pathOf)
    {
        if (components.Count == 0) return;
        var refs = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var component in components)
        {
            string id = A2uiJson.AsString(component["id"]) ?? "";
            var list = new List<string>();
            string type = A2uiJson.AsString(component["component"]) ?? "";
            A2uiCatalog? catalog = component.ContainsKey("@catalogId") ? catalogs.Find(A2uiJson.AsString(component["@catalogId"])) : surfaceCatalog;
            if (catalog is not null && catalog.Components.TryGetValue(type, out var schema))
            {
                foreach (var (key, value) in component) Refs(value, A2uiSchema.PropertySchema(schema, key, catalog), catalog, list);
            }
            refs[id] = list;
        }
        foreach (var id in refs.Keys)
        {
            if (Cycle(id, refs, [], []) is { } cycleAt)
            {
                throw new A2uiException(A2uiErrorKind.Recursion, $"Circular reference: component '{cycleAt}' contains itself.", pathOf(cycleAt));
            }
        }
        if (!strict) return;
        if (!refs.ContainsKey("root")) throw Invalid("The surface has no component with id 'root'.", pathOf(A2uiJson.AsString(components[0]["id"]) ?? ""));
        foreach (var (id, children) in refs)
        {
            foreach (var child in children)
            {
                if (!refs.ContainsKey(child)) throw Invalid($"Component '{id}' refers to '{child}', which does not exist.", pathOf(id));
            }
        }
        var reached = new HashSet<string>(StringComparer.Ordinal);
        var stack = new Stack<string>();
        stack.Push("root");
        while (stack.Count > 0)
        {
            string id = stack.Pop();
            if (!reached.Add(id) || !refs.TryGetValue(id, out var children)) continue;
            foreach (var child in children) stack.Push(child);
        }
        foreach (var component in components)
        {
            string id = A2uiJson.AsString(component["id"]) ?? "";
            if (!reached.Contains(id)) throw Invalid($"Component '{id}' is not reachable from 'root' (an orphan).", pathOf(id));
        }
    }

    private static string? Cycle(string id, Dictionary<string, List<string>> refs, HashSet<string> path, HashSet<string> done)
    {
        if (done.Contains(id)) return null;
        if (!path.Add(id)) return id;
        if (refs.TryGetValue(id, out var children))
        {
            foreach (var child in children)
            {
                if (Cycle(child, refs, path, done) is { } found) return found;
            }
        }
        path.Remove(id);
        done.Add(id);
        return null;
    }

    /// The component ids a property value refers to: Child ids, ChildList ids and template component ids.
    private static void Refs(JsonNode? value, JsonObject? schema, A2uiCatalog catalog, List<string> refs)
    {
        switch (A2uiSchema.CommonKind(schema, catalog))
        {
            case "Child":
                if (A2uiJson.AsString(value) is { } child) refs.Add(child);
                return;
            case "ChildList":
                if (value is JsonArray ids) refs.AddRange(ids.Select(A2uiJson.AsString).OfType<string>());
                else if (A2uiJson.AsString((value as JsonObject)?["componentId"]) is { } template) refs.Add(template);
                return;
        }
        if (value is JsonArray list && schema?["items"] is JsonObject items)
        {
            foreach (var item in list) Refs(item, items, catalog, refs);
        }
        else if (value is JsonObject obj && schema?["properties"] is JsonObject properties)
        {
            foreach (var (key, child) in obj) Refs(child, properties[key] as JsonObject, catalog, refs);
        }
    }
}
