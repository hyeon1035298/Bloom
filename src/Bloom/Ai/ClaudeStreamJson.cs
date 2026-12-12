using System;

namespace Bloom.Ai;

/// Reads the partial-message lines (type "stream_event") of `claude -p --output-format stream-json
/// --include-partial-messages`; the whole-message lines stay with the reader that already parses them.
internal static class ClaudeStreamJson
{
    /// The piece on `line`, or null for any other line (a whole message, a block kind it does not draw, bad JSON).
    public static ClaudeStreamPiece? Read(string line) => throw new NotImplementedException();
}
