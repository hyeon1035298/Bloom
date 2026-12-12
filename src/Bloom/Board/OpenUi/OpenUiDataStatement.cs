using System.Collections.Generic;

namespace Bloom.Board.OpenUi;

/// A Query or Mutation statement with its arguments materialized: the tool name, the tool's arguments, and for a
/// query its defaults. Cards never run tools, so a query reads its defaults and a mutation stays idle until an
/// action tries to run it.
internal sealed record OpenUiDataStatement(string Id, bool IsMutation, OpenUiAst? Tool, OpenUiAst? Args, OpenUiAst? Defaults)
{
    /// Query: the state variables its arguments read.
    public IReadOnlyList<string> Deps { get; init; } = [];

    /// Query: the queries whose results its tool name or arguments read.
    public IReadOnlyList<string> WaitFor { get; init; } = [];
}
