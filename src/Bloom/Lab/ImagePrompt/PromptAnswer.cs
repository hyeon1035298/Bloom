using System.Collections.Generic;

namespace Bloom.Lab;

/// What the AI answered for the prompts: always the one line and the nine layer slots; `Title` and `Reply` only when
/// the answer had them (a first run names the session, a revision says what it changed).
internal sealed record PromptAnswer(string? Title, string? Reply, string OneLine, IReadOnlyList<PromptLayer> Layers);
