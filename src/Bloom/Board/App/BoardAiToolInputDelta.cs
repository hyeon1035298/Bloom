namespace Bloom.Board.App;

/// A piece of the arguments' JSON text of the tool call `CallId`, in order; the pieces joined are the whole argument
/// object once BoardAiToolEnd comes.
internal sealed record BoardAiToolInputDelta(string CallId, string Json) : BoardAiEvent;
