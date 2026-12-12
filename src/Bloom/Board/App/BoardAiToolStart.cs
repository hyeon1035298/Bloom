namespace Bloom.Board.App;

/// The agent began writing a tool call: its id within the turn and the tool (its MCP prefix taken off, as BoardAiToolCall
/// names it). Its arguments follow as BoardAiToolInputDelta pieces until BoardAiToolEnd.
internal sealed record BoardAiToolStart(string CallId, string Tool) : BoardAiEvent;
