namespace Bloom.Ai;

/// One AI a new chat can start on, as the new page's cards offer it: its name, whose mark it carries (AiMark's kind), the
/// model it goes on with (the one last used there), what is left of its plan where Bloom knows it, and whether the chat
/// is on it now.
internal sealed record ChatChoice(string Key, string Name, string? Kind, string Model, SideUsage? Usage, bool Chosen);
