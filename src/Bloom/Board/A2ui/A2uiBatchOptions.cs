using System.Globalization;

namespace Bloom.Board.A2ui;

/// How a batch is checked. Strict (the default, and what a board uses) refuses a component list that is not a
/// complete tree after each message and a call to a function its catalog does not declare; permissive lets a list
/// arrive in pieces. `Culture` is the locale of the format functions while the batch checks its trees.
internal sealed record A2uiBatchOptions(bool Strict = true, CultureInfo? Culture = null)
{
    public static A2uiBatchOptions Default { get; } = new();
}
