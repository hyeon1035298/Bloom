namespace Bloom.Lab;

/// One layer of a layered prompt: its slot (L0 the backmost … L8 the frontmost), a short label for people and the words
/// for the image model. An empty `Prompt` is a slot with nothing in it.
internal sealed record PromptLayer(string Id, string Name, string Prompt);
