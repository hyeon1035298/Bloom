using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Bloom.Board.A2ui;

/// Applies a batch of agent messages to surfaces, all or nothing: every message is checked against the surfaces as
/// the earlier messages left them, every surface it touched must then resolve to a tree, and only when all of that
/// holds does the caller get the changes. The first failure stops the batch and comes back in the protocol's error
/// shape, its path a JSON Pointer into the batch (/2/updateComponents/components/0/text).
/// createSurface for an id that exists is an integrity error; updates to a missing surface are too; deleting a
/// missing surface does nothing. Catalogs sent by an agent are refused.
internal sealed class A2uiBatch
{
    private static readonly HashSet<string> CreateKeys = new(StringComparer.Ordinal) { "surfaceId", "catalogId", "sendDataModel", "components", "dataModel", "metadata" };

    private readonly A2uiCatalogSet _catalogs;
    private readonly Func<string, A2uiSurfaceState?> _lookup;
    private readonly A2uiBatchOptions _options;
    private readonly Dictionary<string, A2uiSurfaceState?> _working = new(StringComparer.Ordinal);
    private readonly List<string> _order = [];
    private readonly Dictionary<(string Surface, string Component), string> _definedAt = [];
    private readonly List<JsonObject> _replies = [];

    private A2uiBatch(A2uiCatalogSet catalogs, Func<string, A2uiSurfaceState?> lookup, A2uiBatchOptions options)
    {
        _catalogs = catalogs;
        _lookup = lookup;
        _options = options;
    }

    /// Applies `messages` (a list, {"messages": [...]}, or one message). `lookup` gives the current state of a
    /// surface id, or null when there is none; it is only read.
    public static A2uiBatchResult Apply(JsonNode? messages, Func<string, A2uiSurfaceState?> lookup, A2uiCatalogSet catalogs, A2uiBatchOptions? options = null)
    {
        var batch = new A2uiBatch(catalogs, lookup, options ?? A2uiBatchOptions.Default);
        string? surface = null;
        try
        {
            var list = A2uiEnvelope.List(messages);
            for (int i = 0; i < list.Count; i++)
            {
                string at = "/" + i;
                var envelope = A2uiEnvelope.Read(list[i], at);
                surface = envelope.Kind is A2uiMessageKind.CallRendererFunction or A2uiMessageKind.AgentFunctionResponse ? null : envelope.SurfaceId;
                batch.Run(envelope, at + "/" + envelope.Key);
            }
            foreach (var id in batch._order)
            {
                surface = id;
                if (batch._working[id] is { } state) batch.CheckTree(state);
            }
        }
        catch (A2uiException e)
        {
            return new A2uiBatchResult([], [e.Error.At(surface, null)], batch._replies);
        }
        var changes = new List<A2uiSurfaceChange>();
        foreach (var id in batch._order)
        {
            var after = batch._working[id];
            bool existed = lookup(id) is not null;
            if (after is null && existed) changes.Add(new A2uiSurfaceChange(id, A2uiChangeKind.Deleted, null));
            else if (after is not null) changes.Add(new A2uiSurfaceChange(id, existed ? A2uiChangeKind.Updated : A2uiChangeKind.Created, after));
        }
        return new A2uiBatchResult(changes, [], batch._replies);
    }

    private A2uiSurfaceState? Get(string id) => _working.TryGetValue(id, out var state) ? state : _lookup(id);

    private void Put(string id, A2uiSurfaceState? state)
    {
        if (!_working.ContainsKey(id)) _order.Add(id);
        _working[id] = state;
    }

    private static A2uiException Invalid(string message, string path) => new(A2uiErrorKind.Validation, message, path);

    private void Run(A2uiEnvelope envelope, string path)
    {
        var body = envelope.Body;
        string id = envelope.SurfaceId;
        switch (envelope.Kind)
        {
            case A2uiMessageKind.CreateSurface:
                Create(id, body, path);
                break;
            case A2uiMessageKind.UpdateComponents:
                var current = Get(id) ?? throw new A2uiException(A2uiErrorKind.Integrity, $"Surface '{id}' does not exist; send createSurface first.", path + "/surfaceId");
                foreach (var (key, _) in body)
                {
                    if (key is not ("surfaceId" or "components")) throw Invalid($"updateComponents may not have the key '{key}'.", path + "/" + A2uiPointer.Escape(key));
                }
                if (!body.ContainsKey("components")) throw Invalid("updateComponents needs components.", path);
                Put(id, Components(current, body["components"], path + "/components"));
                break;
            case A2uiMessageKind.UpdateDataModel:
                var target = Get(id) ?? throw new A2uiException(A2uiErrorKind.Integrity, $"Surface '{id}' does not exist; send createSurface first.", path + "/surfaceId");
                Put(id, target.WithData(DataUpdate(target, body, path)));
                break;
            case A2uiMessageKind.DeleteSurface:
                if (Get(id) is not null) Put(id, null);
                break;
            case A2uiMessageKind.CallRendererFunction:
                _replies.Add(new JsonObject
                {
                    ["version"] = A2uiLimits.ProtocolVersion,
                    ["rendererFunctionResponse"] = new JsonObject
                    {
                        ["functionCallId"] = A2uiJson.AsString(body["functionCallId"]) ?? "",
                        ["error"] = new JsonObject { ["code"] = "INVALID_FUNCTION_CALL", ["message"] = "This renderer does not run functions an agent calls." },
                    },
                });
                break;
            case A2uiMessageKind.AgentFunctionResponse:
                _replies.Add(new A2uiError(A2uiErrorKind.InvalidFunctionCall, "This renderer makes no agent function calls, so no response belongs to it.",
                    FunctionCallId: A2uiJson.AsString(body["functionCallId"]) ?? "").ToMessage());
                break;
        }
    }

    private void Create(string id, JsonObject body, string path)
    {
        if (Get(id) is not null) throw new A2uiException(A2uiErrorKind.Integrity, $"Surface '{id}' already exists.", path + "/surfaceId");
        foreach (var (key, _) in body)
        {
            string at = path + "/" + A2uiPointer.Escape(key);
            if (key is "inlineCatalogs" or "catalog") throw Invalid("Catalogs sent by an agent are not accepted; use a catalog this renderer lists.", at);
            if (key == "theme") throw Invalid("createSurface has no theme in protocol 1.0.", at);
            if (!CreateKeys.Contains(key)) throw Invalid($"createSurface may not have the key '{key}'.", at);
        }
        string? catalogId = null;
        if (body.TryGetPropertyValue("catalogId", out var catalogNode))
        {
            catalogId = A2uiJson.AsString(catalogNode) ?? throw Invalid("catalogId must be a string.", path + "/catalogId");
            var catalog = _catalogs.Find(catalogId) ?? throw new A2uiException(A2uiErrorKind.Catalog, $"Catalog not found: {catalogId}", path + "/catalogId");
            if (catalog.ProtocolVersion != A2uiLimits.ProtocolVersion)
            {
                throw new A2uiException(A2uiErrorKind.Catalog, $"Catalog '{catalogId}' is for protocol version {catalog.ProtocolVersion}, not {A2uiLimits.ProtocolVersion}.", path + "/catalogId");
            }
        }
        bool send = false;
        if (body.TryGetPropertyValue("sendDataModel", out var sendNode))
        {
            var kind = A2uiJson.KindOf(sendNode);
            if (kind is not (JsonValueKind.True or JsonValueKind.False)) throw Invalid("sendDataModel must be true or false.", path + "/sendDataModel");
            send = kind == JsonValueKind.True;
        }
        JsonObject? metadata = null;
        if (body.TryGetPropertyValue("metadata", out var metadataNode))
        {
            A2uiValidator.CheckMetadata(metadataNode, path + "/metadata");
            metadata = metadataNode!.DeepClone().AsObject();
        }
        var data = new JsonObject();
        if (body.TryGetPropertyValue("dataModel", out var dataNode) && dataNode is not null)
        {
            if (dataNode is not JsonObject given) throw new A2uiException(A2uiErrorKind.Data, "dataModel must be an object.", path + "/dataModel");
            data = given.DeepClone().AsObject();
            A2uiJson.CheckData(data, path + "/dataModel");
        }
        var state = new A2uiSurfaceState(id, catalogId, send, metadata, [], data);
        if (body.TryGetPropertyValue("components", out var components) && components is not null) state = Components(state, components, path + "/components");
        Put(id, state);
    }

    /// The surface with the message's components merged in (a component replaces the one with its id), checked.
    private A2uiSurfaceState Components(A2uiSurfaceState state, JsonNode? node, string path)
    {
        if (node is not JsonArray list) throw Invalid("components must be a list.", path);
        var surfaceCatalog = _catalogs.Find(state.CatalogId);
        var merged = state.Components.ToList();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (int j = 0; j < list.Count; j++)
        {
            string at = path + "/" + j;
            A2uiValidator.CheckComponent(list[j], _catalogs, surfaceCatalog, _options.Strict, at);
            var component = list[j]!.DeepClone().AsObject();
            string id = A2uiJson.AsString(component["id"])!;
            if (!seen.Add(id)) throw new A2uiException(A2uiErrorKind.Integrity, $"Duplicate component id '{id}' in one message.", at + "/id");
            int index = merged.FindIndex(c => A2uiJson.AsString(c["id"]) == id);
            if (index >= 0) merged[index] = component;
            else merged.Add(component);
            _definedAt[(state.SurfaceId, id)] = at;
        }
        A2uiJson.CheckComponents(new JsonArray(merged.Select(c => (JsonNode)c.DeepClone()).ToArray()), path);
        A2uiValidator.CheckTopology(merged, _catalogs, surfaceCatalog, _options.Strict, id => PathOf(state.SurfaceId, id) ?? path);
        return state.With(merged, state.Data);
    }

    private string? PathOf(string surface, string component) => _definedAt.TryGetValue((surface, component), out var at) ? at : null;

    /// The data model after an updateDataModel: the value at `path` (the root when omitted), or the key removed when
    /// the value is omitted or null.
    private static JsonObject DataUpdate(A2uiSurfaceState state, JsonObject body, string path)
    {
        foreach (var (key, _) in body)
        {
            if (key is not ("surfaceId" or "path" or "value")) throw Invalid($"updateDataModel may not have the key '{key}'.", path + "/" + A2uiPointer.Escape(key));
        }
        string dataPath = "/";
        if (body.TryGetPropertyValue("path", out var pathNode)) dataPath = A2uiJson.AsString(pathNode) ?? throw Invalid("path must be a string.", path + "/path");
        try
        {
            var data = A2uiPointer.Set(state.Data.DeepClone(), dataPath, A2uiJson.Clone(body["value"]));
            if (data is not JsonObject obj) throw new A2uiException(A2uiErrorKind.Data, "The data model root must be an object.");
            A2uiJson.CheckData(obj);
            return obj;
        }
        catch (A2uiException e)
        {
            throw new A2uiException(e.Error.At(null, path + "/value"));
        }
    }

    /// Resolves the surface's tree; a node that fails makes the batch fail, pointing at the property that failed.
    private void CheckTree(A2uiSurfaceState state)
    {
        var tree = state.Resolve(_catalogs, _options.Culture);
        if (tree.Error is { } error) throw new A2uiException(error with { Kind = error.Kind == A2uiErrorKind.Recursion ? A2uiErrorKind.Recursion : A2uiErrorKind.Validation });
        foreach (var node in tree.Nodes)
        {
            if (node.Error is not { } nodeError) continue;
            string? at = PathOf(state.SurfaceId, node.ComponentId);
            var kind = nodeError.Kind == A2uiErrorKind.Catalog ? A2uiErrorKind.Catalog : A2uiErrorKind.Validation;
            throw new A2uiException(nodeError with { Kind = kind, Path = at is null ? nodeError.Path : at + (nodeError.Path ?? "") });
        }
    }
}
