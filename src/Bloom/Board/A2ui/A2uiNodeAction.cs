using System;
using System.Globalization;
using System.Text.Json.Nodes;

namespace Bloom.Board.A2ui;

/// A control's action, resolved against the data model as it is now: the message for the agent, the link to open,
/// the text to copy, or the new data model. `Error` is set instead when the action cannot run (a link that is not
/// http or https, a write the data limits refuse); the error is in the protocol's shape for the agent.
internal sealed record A2uiNodeAction(A2uiActionKind Kind)
{
    /// SendToAgent: the `action` body without its timestamp (name, surfaceId, sourceComponentId, context, userMessage).
    public JsonObject? Event { get; init; }

    public string? Url { get; init; }

    public string? Text { get; init; }

    /// DataChange: the whole new data model.
    public JsonObject? Data { get; init; }

    public A2uiError? Error { get; init; }

    public static A2uiNodeAction Failed(A2uiError error) => new(A2uiActionKind.None) { Error = error };

    /// The renderer-to-agent message for a SendToAgent action pressed at `when`.
    public JsonObject ToMessage(DateTimeOffset when)
    {
        var body = Event?.DeepClone().AsObject() ?? throw new InvalidOperationException("Only an agent action has a message.");
        body["timestamp"] = when.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
        return new JsonObject { ["version"] = A2uiLimits.ProtocolVersion, ["action"] = body };
    }
}
