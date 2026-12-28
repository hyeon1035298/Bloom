using System;

namespace Bloom.Ai;

/// How many of a bar's tokens went to each of the AIs that have a colour of their own; what is left of the bar's total
/// went to others.
internal readonly record struct TokenSplit(long Claude, long ChatGpt, long Gemini)
{
    /// `tokens` more of a provider's model.
    public TokenSplit With(string provider, string? model, long tokens) => KindOf(provider, model) switch
    {
        "claude" => this with { Claude = Claude + tokens },
        "chatgpt" => this with { ChatGpt = ChatGpt + tokens },
        "gemini" => this with { Gemini = Gemini + tokens },
        _ => this,
    };

    /// Whose AI a log's model is: "claude", "chatgpt" or "gemini" (Antigravity runs all three), null for another.
    public static string? KindOf(string provider, string? model) => provider switch
    {
        "codex" => "chatgpt",
        "claude" => "claude",
        AntigravityLog.Provider when model?.Contains("claude", StringComparison.OrdinalIgnoreCase) == true => "claude",
        AntigravityLog.Provider when model?.Contains("gpt", StringComparison.OrdinalIgnoreCase) == true => "chatgpt",
        AntigravityLog.Provider => "gemini",
        _ => null,
    };
}
