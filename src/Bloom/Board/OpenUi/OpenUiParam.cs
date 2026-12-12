using System.Text.Json.Nodes;

namespace Bloom.Board.OpenUi;

/// One positional parameter of a component, function or action: its name, whether it is required, its schema default
/// (HasDefault tells a `default: null` from no default), and its JSON Schema with data `$ref`s inlined.
internal sealed record OpenUiParam(string Name, bool Required, bool HasDefault, OpenUiValue Default, JsonNode? Schema);
