using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

namespace Bloom.Board.A2ui;

/// The outcome of a batch: every surface it changed, or (when Ok is false) nothing changed and Errors says why.
/// Replies are messages for the agent that are not errors of the batch (answers to function calls this renderer
/// does not take).
internal sealed record A2uiBatchResult(IReadOnlyList<A2uiSurfaceChange> Changes, IReadOnlyList<A2uiError> Errors, IReadOnlyList<JsonObject> Replies)
{
    public bool Ok => Errors.Count == 0;

    /// The protocol's error messages for the agent, one per error.
    public IEnumerable<JsonObject> ErrorMessages => Errors.Select(e => e.ToMessage());
}
