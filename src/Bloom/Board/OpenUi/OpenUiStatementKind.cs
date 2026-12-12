namespace Bloom.Board.OpenUi;

/// What a statement declares (spec/language.md, section 2.1), read from its name and the shape of its expression.
internal enum OpenUiStatementKind
{
    /// `name = expr`: a value, usually a component.
    Value,

    /// `$name = expr`: a state variable and its default.
    State,

    /// `name = Query(...)`: data a tool returns.
    Query,

    /// `name = Mutation(...)`: a tool call an action runs.
    Mutation,
}
