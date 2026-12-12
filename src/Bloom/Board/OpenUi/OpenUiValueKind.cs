namespace Bloom.Board.OpenUi;

/// What an OpenUiValue holds. The first six are the language's data values (spec/language.md, section 3.1); the rest
/// exist only inside a parsed or evaluated program.
internal enum OpenUiValueKind
{
    Null,
    Boolean,
    Number,
    String,
    Array,
    Object,

    /// A component instance.
    Node,

    /// An action plan: the steps a click runs, in order.
    Action,

    /// A two-way binding of a prop to a $variable, with the variable's current value.
    Binding,

    /// An expression the parser keeps for evaluation (only in a parsed program, never in an evaluated tree).
    Expression,
}
