using System.Collections.Generic;
using System.Text.Json.Nodes;

namespace Bloom.Board.A2ui;

/// A component's `@checks`, evaluated: every failing ValidationResult in declaration order, the messages of the
/// failing ones with severity error, and whether none of those failed. Warnings and info do not make a component
/// invalid. A Button with an invalid check is disabled.
internal sealed record A2uiValidation(bool IsValid, IReadOnlyList<string> Errors, JsonArray Results)
{
    public static A2uiValidation Valid { get; } = new(true, [], []);
}
