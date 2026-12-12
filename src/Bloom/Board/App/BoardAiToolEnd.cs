namespace Bloom.Board.App;

/// All the arguments of the tool call `CallId` came.
internal sealed record BoardAiToolEnd(string CallId) : BoardAiEvent;
