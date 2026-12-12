using System.Collections.Generic;
using System.Text.Json.Nodes;

namespace Bloom.Board.OpenUi;

/// A callable name: a built-in function or action, Action, or one of the library's functions and actions. Built-ins
/// coerce their own arguments and are never schema-checked; a lazy one reads its arguments unevaluated (@Each's
/// template, @Set's target).
internal sealed record OpenUiCallDef(OpenUiCallKind Kind, IReadOnlyList<OpenUiParam> Params, bool Builtin, bool Lazy)
{
    /// The library's `params` object schema (properties and required), for checking arguments at run time.
    public JsonObject? ParamsSchema { get; init; }

    /// The library's `returns` schema of a function, or null.
    public JsonNode? Returns { get; init; }
}
