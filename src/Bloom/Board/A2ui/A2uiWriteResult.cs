using System.Text.Json.Nodes;

namespace Bloom.Board.A2ui;

/// The outcome of writing a user's value into a data model: the whole new data model, or why it was refused.
internal sealed record A2uiWriteResult(JsonObject? Data, A2uiError? Error)
{
    public bool Ok => Error is null;
}
