using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;

namespace Bloom.Board.A2ui;

/// One surface: its id, default catalog, whether actions carry the data model, its components in order, and its
/// data model. Immutable; a batch or a write gives a new state. The two stored values (the component list and the
/// data model) round-trip through ComponentsJson and DataJson, which a board keeps in a card's `ui.components` and
/// `ui.data` fields.
internal sealed class A2uiSurfaceState
{
    private readonly List<JsonObject> _components;
    private readonly JsonObject _data;

    internal A2uiSurfaceState(string surfaceId, string? catalogId, bool sendDataModel, JsonObject? metadata, List<JsonObject> components, JsonObject data, A2uiError? loadError = null)
    {
        SurfaceId = surfaceId;
        CatalogId = catalogId;
        SendDataModel = sendDataModel;
        Metadata = metadata;
        _components = components;
        _data = data;
        LoadError = loadError;
    }

    public string SurfaceId { get; }

    /// The surface's default catalog, or null when every component and call names its own.
    public string? CatalogId { get; }

    public bool SendDataModel { get; }

    /// The surface's createSurface metadata ({"extensions": {...}}), or null.
    public JsonObject? Metadata { get; }

    /// Why the stored values did not load (they are kept as they were and the tree shows nothing).
    public A2uiError? LoadError { get; }

    internal IReadOnlyList<JsonObject> Components => _components;

    internal JsonObject Data => _data;

    /// A surface from its stored values. Never throws: values that fail the catalog or the limits are kept as they
    /// are, with LoadError set.
    public static A2uiSurfaceState Load(string surfaceId, string? catalogId, bool sendDataModel, JsonNode? components, JsonNode? data, A2uiCatalogSet catalogs)
    {
        var list = (components as JsonArray)?.OfType<JsonObject>().Select(c => c.DeepClone().AsObject()).ToList() ?? [];
        var model = data is JsonObject obj ? obj.DeepClone().AsObject() : [];
        try
        {
            if (components is not null and not JsonArray) throw new A2uiException(A2uiErrorKind.Validation, "The stored components are not a list.");
            if (data is not null and not JsonObject) throw new A2uiException(A2uiErrorKind.Data, "The stored data model is not an object.");
            A2uiJson.CheckData(model);
            A2uiJson.CheckComponents(new JsonArray(list.Select(c => (JsonNode)c.DeepClone()).ToArray()), "");
            var surfaceCatalog = catalogs.Find(catalogId);
            if (catalogId is not null && surfaceCatalog is null) throw new A2uiException(A2uiErrorKind.Catalog, $"Catalog not found: {catalogId}");
            var ids = new HashSet<string>(System.StringComparer.Ordinal);
            for (int i = 0; i < list.Count; i++)
            {
                A2uiValidator.CheckComponent(list[i], catalogs, surfaceCatalog, strict: true, "/" + i);
                if (!ids.Add(A2uiJson.AsString(list[i]["id"])!)) throw new A2uiException(A2uiErrorKind.Integrity, $"Duplicate component id '{list[i]["id"]}'.", "/" + i);
            }
            A2uiValidator.CheckTopology(list, catalogs, surfaceCatalog, strict: true, id => "/" + list.FindIndex(c => A2uiJson.AsString(c["id"]) == id));
            return new A2uiSurfaceState(surfaceId, catalogId, sendDataModel, null, list, model);
        }
        catch (A2uiException e)
        {
            return new A2uiSurfaceState(surfaceId, catalogId, sendDataModel, null, list, model, e.Error with { SurfaceId = surfaceId });
        }
    }

    /// The component list to store, a copy.
    public JsonArray ComponentsJson() => new(_components.Select(c => (JsonNode)c.DeepClone()).ToArray());

    /// The data model to store, a copy.
    public JsonObject DataJson() => _data.DeepClone().AsObject();

    /// The tree to draw. `culture` sets the format functions' locale (en-US when null).
    public A2uiTree Resolve(A2uiCatalogSet catalogs, CultureInfo? culture = null) =>
        LoadError is not null
            ? A2uiTree.Failed(LoadError)
            : A2uiTree.Build(SurfaceId, _components, _data, catalogs.Find(CatalogId), catalogs, culture);

    /// A user's value written at an absolute data path (an input's A2uiNode.ValuePath): the new data model, or the
    /// error when the path cannot be written or the result passes a data limit. This state is not changed.
    public A2uiWriteResult Write(string path, JsonNode? value)
    {
        try
        {
            if (!path.StartsWith('/')) throw new A2uiException(A2uiErrorKind.Data, $"'{path}' is not an absolute data path.");
            var data = A2uiPointer.Set(_data.DeepClone(), path, value?.DeepClone());
            A2uiJson.CheckData(data);
            return new A2uiWriteResult(data!.AsObject(), null);
        }
        catch (A2uiException e)
        {
            return new A2uiWriteResult(null, e.Error with { SurfaceId = SurfaceId, Path = e.Error.Path ?? path });
        }
    }

    /// This surface with another data model (one a write or an action returned).
    public A2uiSurfaceState WithData(JsonObject data) => new(SurfaceId, CatalogId, SendDataModel, Metadata, _components, data.DeepClone().AsObject(), LoadError);

    internal A2uiSurfaceState With(List<JsonObject> components, JsonObject data) => new(SurfaceId, CatalogId, SendDataModel, Metadata, components, data);

    /// The data model as the protocol sends it beside an action when SendDataModel is set:
    /// {"version": "1.0", "surfaces": {"<surfaceId>": {...}}}.
    public JsonObject DataModelMessage() =>
        new() { ["version"] = A2uiLimits.ProtocolVersion, ["surfaces"] = new JsonObject { [SurfaceId] = DataJson() } };
}
