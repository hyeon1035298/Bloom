using System.Collections.Generic;
using System.Linq;

namespace Bloom.Board.OpenUi;

/// One component of a library: its props in positional order and the props its signature marks `$binding<...>`.
internal sealed record OpenUiComponentSpec(string Name, IReadOnlyList<OpenUiParam> Params, IReadOnlySet<string> Bindable)
{
    /// The short signature hint an error carries: prop names in order, required ones starred.
    public string SignatureHint => OpenUiLibrary.SignatureHint(Name, Params);

    public OpenUiParam? Param(string name) => Params.FirstOrDefault(p => p.Name == name);
}
