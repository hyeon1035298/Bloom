using System.Collections.Generic;

namespace Bloom.Board.OpenUi;

/// One parse of a program: the entry's component tree before evaluation (props may still hold expressions), what
/// went wrong, the statements, the state defaults, and the queries and mutations. A session evaluates it.
internal sealed class OpenUiProgram
{
    public required OpenUiLibrary Library { get; init; }

    /// The entry statement's component, materialized; null when the entry gives none or there is no entry.
    public OpenUiNode? Root { get; init; }

    /// An entry such as `root = $t ? A : B`, which picks its component when evaluated.
    public OpenUiAst? RootExpression { get; init; }

    /// The entry statement's name: `root`, or the first statement calling the library's root component.
    public string? EntryId { get; init; }

    public IReadOnlyList<OpenUiError> Errors { get; init; } = [];

    /// Referenced names with no statement (or met again inside their own definition), each once.
    public IReadOnlyList<string> Unresolved { get; init; } = [];

    /// Value statements the entry does not reach.
    public IReadOnlyList<string> Orphans { get; init; } = [];

    /// True while a statement is still open (the text was closed automatically to parse it).
    public bool Incomplete { get; init; }

    /// The statements by name in first-seen order; a later definition of a name replaced the earlier one.
    public IReadOnlyList<OpenUiStatement> Statements { get; init; } = [];

    /// Each `$name`'s default, declared or (for an undeclared `$name`) null, in declaration order.
    public IReadOnlyDictionary<string, OpenUiValue> StateDefaults { get; init; } = new Dictionary<string, OpenUiValue>();

    public IReadOnlyList<OpenUiDataStatement> Queries { get; init; } = [];

    public IReadOnlyList<OpenUiDataStatement> Mutations { get; init; } = [];

    /// True when a limit refused the whole program: nothing renders and Errors says why.
    public bool Refused { get; init; }
}
