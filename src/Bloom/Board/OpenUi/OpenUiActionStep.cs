using System.Collections.Generic;

namespace Bloom.Board.OpenUi;

/// One step of an action plan, built when the plan's call is evaluated. @Set keeps its value as an expression, so the
/// click reads the state of that moment; the other steps hold values already evaluated.
internal sealed class OpenUiActionStep
{
    public required OpenUiActionStepKind Kind { get; init; }

    /// Run: the query or mutation statement. Custom: the action's name.
    public string? Name { get; init; }

    /// Run: true for a mutation, false for a query.
    public bool IsMutation { get; init; }

    /// ToAssistant: the message.
    public string Message { get; init; } = "";

    /// ToAssistant: the context, or null when none was given.
    public OpenUiValue? Context { get; init; }

    /// OpenUrl: the address.
    public string Url { get; init; } = "";

    /// Set: the $variable.
    public string? Target { get; init; }

    /// Set: the value, evaluated when the step runs.
    public OpenUiAst? Value { get; init; }

    /// Reset: the $variables.
    public IReadOnlyList<string> Targets { get; init; } = [];

    /// Custom: the arguments keyed by the action's param names, in the params' order.
    public IReadOnlyDictionary<string, OpenUiValue> Params { get; init; } = new Dictionary<string, OpenUiValue>();
}
