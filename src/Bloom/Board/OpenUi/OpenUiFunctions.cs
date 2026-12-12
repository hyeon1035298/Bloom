using System;
using System.Collections.Generic;

namespace Bloom.Board.OpenUi;

/// The implementations of a library's custom functions, by name. A LibrarySpec only describes a function; the host
/// supplies what it does. Each implementation gets its arguments checked against the params schema, keyed by param
/// name, and returns a value the returns schema checks. A call to a function with no implementation is null.
internal sealed class OpenUiFunctions
{
    public static readonly OpenUiFunctions Empty = new([]);

    private readonly Dictionary<string, Func<IReadOnlyDictionary<string, OpenUiValue>, OpenUiValue>> _functions;

    public OpenUiFunctions(IEnumerable<KeyValuePair<string, Func<IReadOnlyDictionary<string, OpenUiValue>, OpenUiValue>>> functions) =>
        _functions = new(functions, StringComparer.Ordinal);

    public bool TryGet(string name, out Func<IReadOnlyDictionary<string, OpenUiValue>, OpenUiValue> function) =>
        _functions.TryGetValue(name, out function!);
}
