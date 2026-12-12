namespace Bloom.Ai;

/// One partial-message piece of a `claude -p` stream. Index is the content block's place in its message (a BlockEnd
/// names its block only by it); Id and Tool come with ToolStart, Text with TextDelta and ToolInputDelta.
internal sealed record ClaudeStreamPiece(ClaudeStreamPieceKind Kind, int Index, string? Id = null, string? Tool = null, string? Text = null);
