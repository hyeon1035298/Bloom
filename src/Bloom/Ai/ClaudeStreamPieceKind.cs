namespace Bloom.Ai;

/// What one partial-message line of `claude -p --output-format stream-json --include-partial-messages` carries.
internal enum ClaudeStreamPieceKind
{
    /// A piece of an assistant text block (content_block_delta, text_delta).
    TextDelta,

    /// A tool_use block began (content_block_start): its id and tool name.
    ToolStart,

    /// A piece of a tool call's argument JSON (content_block_delta, input_json_delta).
    ToolInputDelta,

    /// A content block ended (content_block_stop); for a tool_use block, its arguments are whole.
    BlockEnd,
}
