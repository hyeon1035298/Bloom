using System;

namespace Bloom.Board.App;

/// Reads top-level fields of a JSON object whose text is still coming (a tool call's arguments, piece by piece), without
/// waiting for the closing brace: a field nested inside another value never counts.
internal static class PartialJsonField
{
    /// The top-level string field `key` of `json` as far as it has come; null when it has not begun or is not a string.
    public static PartialJsonText? String(string json, string key) => throw new NotImplementedException();

    /// The top-level number field `key` of `json`, once the number is whole (a following comma or brace came); null
    /// before, or when it is not a number.
    public static double? Number(string json, string key) => throw new NotImplementedException();
}
