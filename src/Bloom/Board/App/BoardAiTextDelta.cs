namespace Bloom.Board.App;

/// A piece of the reply the agent is writing, as it comes (a runner that reads partial messages raises these before the
/// whole message comes as BoardAiText).
internal sealed record BoardAiTextDelta(string Text) : BoardAiEvent;
