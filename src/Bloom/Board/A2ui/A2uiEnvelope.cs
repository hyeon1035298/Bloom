using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Bloom.Board.A2ui;

/// One agent message read for its version and kind: {"version": "1.0", "<kind>": {...}} with exactly one kind.
/// `Key` is the kind's JSON name, `Body` its object.
internal sealed record A2uiEnvelope(A2uiMessageKind Kind, string Key, JsonObject Body)
{
    private static readonly Dictionary<string, A2uiMessageKind> Kinds = new(StringComparer.Ordinal)
    {
        ["createSurface"] = A2uiMessageKind.CreateSurface,
        ["updateComponents"] = A2uiMessageKind.UpdateComponents,
        ["updateDataModel"] = A2uiMessageKind.UpdateDataModel,
        ["deleteSurface"] = A2uiMessageKind.DeleteSurface,
        ["callRendererFunction"] = A2uiMessageKind.CallRendererFunction,
        ["agentFunctionResponse"] = A2uiMessageKind.AgentFunctionResponse,
    };

    /// Message keys of earlier protocol versions, refused by name so the agent learns which version this is.
    private static readonly HashSet<string> Legacy = new(StringComparer.Ordinal) { "beginRendering", "surfaceUpdate", "dataModelUpdate", "updateSurface" };

    private static A2uiException Invalid(string message, string path) => new(A2uiErrorKind.Validation, message, path);

    /// Reads the message at `path` (a JSON Pointer into what the agent sent).
    public static A2uiEnvelope Read(JsonNode? message, string path)
    {
        if (message is not JsonObject obj) throw Invalid("A message must be a JSON object.", path);
        if (!obj.TryGetPropertyValue("version", out var versionNode)) throw Invalid("Missing required version field.", path);
        string version = A2uiJson.AsString(versionNode) ?? A2uiJson.ToJsonText(versionNode);
        if (version != A2uiLimits.ProtocolVersion) throw Invalid($"Unsupported protocol version '{version}'; this renderer speaks {A2uiLimits.ProtocolVersion}.", path + "/version");
        var keys = obj.Select(e => e.Key).Where(k => k != "version").ToList();
        foreach (var key in keys)
        {
            if (Legacy.Contains(key)) throw Invalid($"action '{key}' is not supported in protocol version {A2uiLimits.ProtocolVersion}.", path + "/" + key);
            if (!Kinds.ContainsKey(key)) throw Invalid($"Unknown message key '{key}'.", path + "/" + A2uiPointer.Escape(key));
        }
        if (keys.Count > 1) throw Invalid("Message contains multiple conflicting update actions.", path);
        if (keys.Count == 0) throw Invalid("A message needs one of " + string.Join(", ", Kinds.Keys) + ".", path);
        string kind = keys[0];
        if (obj[kind] is not JsonObject body) throw Invalid($"\"{kind}\" must be an object.", path + "/" + kind);
        var envelope = new A2uiEnvelope(Kinds[kind], kind, body);
        if (envelope.Kind is A2uiMessageKind.CreateSurface or A2uiMessageKind.UpdateComponents or A2uiMessageKind.UpdateDataModel or A2uiMessageKind.DeleteSurface)
        {
            if (!body.TryGetPropertyValue("surfaceId", out var id) || A2uiJson.KindOf(id) != JsonValueKind.String) throw Invalid("surfaceId must be a string.", path + "/" + kind + "/surfaceId");
            if (id!.GetValue<string>().Length == 0) throw Invalid("surfaceId must not be empty.", path + "/" + kind + "/surfaceId");
        }
        return envelope;
    }

    public string SurfaceId => A2uiJson.AsString(Body["surfaceId"]) ?? "";

    /// The list of messages a batch holds: a JSON array, {"messages": [...]}, or one message.
    public static JsonArray List(JsonNode? batch) => batch switch
    {
        JsonArray list => list,
        JsonObject wrapper when wrapper["messages"] is JsonArray inner && !wrapper.ContainsKey("version") => inner,
        null => [],
        _ => [batch.DeepClone()],
    };
}
