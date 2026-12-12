using System.Text.Json;
using System.Text.Json.Nodes;

namespace Bloom.Board.A2ui;

/// Resolves a control's `action` against the data model: an event becomes the `action` message for the agent (its
/// context and userMessage resolved now), a function call runs locally. The local functions are openUrl (basic),
/// setValue, toggleValue and copyText (board); each needs a user action, and openUrl opens only http and https links.
/// Another function used as an action is evaluated for nothing. Never throws: a failure is the action's Error.
internal static class A2uiAction
{
    public static A2uiNodeAction Resolve(JsonNode? action, A2uiScope scope, string surfaceId, string sourceComponentId)
    {
        try
        {
            if (action is JsonObject obj && obj["event"] is JsonObject ev) return Event(ev, scope, surfaceId, sourceComponentId);
            if (action is JsonObject wrapper && wrapper["functionCall"] is JsonObject call) return Function(call, scope);
            throw new A2uiException(A2uiErrorKind.InvalidAction, "An action holds exactly one of \"event\" or \"functionCall\".");
        }
        catch (A2uiException e)
        {
            var kind = e.Error.Kind is A2uiErrorKind.InvalidAction or A2uiErrorKind.Execution ? e.Error.Kind : A2uiErrorKind.Execution;
            return A2uiNodeAction.Failed(e.Error with { Kind = kind, SurfaceId = surfaceId });
        }
    }

    private static A2uiNodeAction Event(JsonObject ev, A2uiScope scope, string surfaceId, string sourceComponentId)
    {
        if (A2uiJson.AsString(ev["name"]) is not { Length: > 0 } name) throw Invalid("An event action needs a name.");
        var body = new JsonObject { ["name"] = name, ["surfaceId"] = surfaceId, ["sourceComponentId"] = sourceComponentId };
        if (ev.TryGetPropertyValue("userMessage", out var rawMessage))
        {
            if (A2uiBinding.Resolve(rawMessage, scope) is not JsonValue message || A2uiJson.KindOf(message) != JsonValueKind.String)
            {
                throw Invalid("An event's userMessage must be a string.");
            }
            body["userMessage"] = message;
        }
        var context = new JsonObject();
        switch (ev["context"])
        {
            case null:
                break;
            case JsonObject raw:
                foreach (var (key, value) in raw) context[key] = A2uiBinding.Resolve(value, scope);
                break;
            default:
                throw Invalid("An event's context must be an object.");
        }
        body["context"] = context;
        return new A2uiNodeAction(A2uiActionKind.SendToAgent) { Event = body };
    }

    private static A2uiException Invalid(string message) => new(A2uiErrorKind.InvalidAction, message);

    private static A2uiException Failed(string message) => new(A2uiErrorKind.Execution, message);

    private static A2uiNodeAction Function(JsonObject call, A2uiScope scope)
    {
        string name = A2uiJson.AsString(call["@call"]) ?? throw Invalid("A function call action needs \"@call\".");
        var args = call["args"] as JsonObject ?? [];
        if (name is "openUrl" or "copyText" or "setValue" or "toggleValue")
        {
            var catalog = new A2uiSchema(scope.Catalogs, scope.Catalog, strict: true).CatalogFor(call, name, "");
            if (!catalog.Functions.ContainsKey(name)) throw Failed($"Unrecognized function '{name}' in catalog '{catalog.Id}'.");
            if (!scope.UserActivation) throw Failed($"{name} runs only from a user action, such as pressing a button.");
        }
        switch (name)
        {
            case "openUrl":
                string url = A2uiJson.ToText(A2uiBinding.Resolve(args["url"], scope));
                if (url.Trim().Length == 0) return new A2uiNodeAction(A2uiActionKind.None);
                string link = A2uiUrls.Link(url) ?? throw Failed("openUrl opens only http and https links.");
                return new A2uiNodeAction(A2uiActionKind.OpenUrl) { Url = link };
            case "copyText":
                return new A2uiNodeAction(A2uiActionKind.CopyText) { Text = A2uiJson.ToText(A2uiBinding.Resolve(args["text"], scope)) };
            case "setValue":
                return Write(scope, args, A2uiBinding.Resolve(args["value"], scope));
            case "toggleValue":
                string path = scope.Absolute(PathArg(args));
                return Write(scope, args, JsonValue.Create(!A2uiBinding.ToBool(A2uiPointer.Get(scope.Data, path))));
            default:
                A2uiBinding.Call(call, scope, 1);
                return new A2uiNodeAction(A2uiActionKind.None);
        }
    }

    private static string PathArg(JsonObject args) =>
        A2uiJson.AsString(args["path"]) ?? throw Failed("setValue and toggleValue need a string path.");

    private static A2uiNodeAction Write(A2uiScope scope, JsonObject args, JsonNode? value)
    {
        string path = scope.Absolute(PathArg(args));
        var data = A2uiPointer.Set(A2uiJson.Clone(scope.Data) ?? new JsonObject(), path, value);
        A2uiJson.CheckData(data);
        return new A2uiNodeAction(A2uiActionKind.DataChange) { Data = data!.AsObject() };
    }
}
