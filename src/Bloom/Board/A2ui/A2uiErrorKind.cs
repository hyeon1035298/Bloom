namespace Bloom.Board.A2ui;

/// What went wrong, finer than the protocol's error codes: the code an agent sees comes from it (A2uiError.Code), and
/// tests compare it with the categories of the protocol's conformance suite.
internal enum A2uiErrorKind
{
    /// A message or component the protocol or a catalog does not allow.
    Validation,

    /// A surface lifecycle fault: a second createSurface for one id, an update to a surface that does not exist.
    Integrity,

    /// A component graph with a cycle, or nesting past a limit.
    Recursion,

    /// A catalog that is not registered, or a surface without a default catalog where one is needed.
    Catalog,

    /// A bad data path or data write: a forbidden segment, a write through a plain value, a limit.
    Data,

    /// A formatString template that does not parse.
    Parse,

    /// A bound value that could not be evaluated (unknown function, a function that needs a user action, a bad regex).
    Expression,

    /// A local function that ran from an action and failed.
    Execution,

    /// An action that is not well formed.
    InvalidAction,

    /// A function call the renderer refuses to run for an agent.
    InvalidFunctionCall,
}
