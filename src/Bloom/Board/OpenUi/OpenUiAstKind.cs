namespace Bloom.Board.OpenUi;

/// The kinds of expression node (spec/language.md, sections 1.5 and 1.6).
internal enum OpenUiAstKind
{
    /// A call: a component, a built-in, a library function, an action, Query, Mutation or Action.
    Call,
    String,
    Number,
    Boolean,
    Null,
    Array,
    Object,

    /// A bare name that refers to a statement (or, inside @Each, to the loop variable).
    Ref,

    /// A reference that did not resolve (a missing statement, or one that closes a cycle).
    Placeholder,

    /// A $variable read from the state store.
    StateRef,

    /// A reference to a query or mutation statement, resolved to its result when evaluated.
    RuntimeRef,
    Binary,
    Unary,
    Ternary,

    /// `a.field`.
    Member,

    /// `a[index]`.
    Index,

    /// `$name = expression` inside an expression: a binding that writes through the expression.
    Assign,

    /// A value put in place of a name, such as an @Each item.
    Constant,
}
