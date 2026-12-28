using System;
using Bloom.Ai;
using Bloom.Core;

namespace Bloom.Lab;

/// Which AI a lab session asks: the side ("claude" | "chatgpt" | "omp" | "api"), an AiModels id and a thinking level
/// (null = the model's own default). Settings.LabProvider / LabModel / LabEffort override; what is left unset follows the
/// AI chat's side, with Opus on Claude and a high level on Claude and ChatGPT, the chat's own level elsewhere.
internal sealed record LabAiChoice(string Provider, string Model, string? Effort)
{
    public const string ClaudeModel = "opus", Level = "high";

    public static LabAiChoice Default()
    {
        var s = Settings.Current;
        return Resolve(s.LabProvider, s.LabModel, s.LabEffort, s.AiProvider, AiModels.DefaultModel, m => AiModels.DefaultEffort(m), (m, level) => AiModels.Fit(m, level));
    }

    /// The choice for the settings given: `defaultModel` is the model a side's new chats use, `chatEffort` the chat's level
    /// for a model, `fit` the level a model takes nearest to one asked for (AiModels' own, passed in so the rule can be checked
    /// without a catalog).
    public static LabAiChoice Resolve(string? provider, string? model, string? effort, string chatProvider,
        Func<string, string> defaultModel, Func<string, string> chatEffort, Func<string, string, string> fit)
    {
        string? setModel = Some(model);
        string side = Some(provider) ?? (setModel is null ? null : AiModels.Provider(setModel)) ?? chatProvider;
        if (side == "t3") side = chatProvider; // a T3 thread's model has no lab side of its own
        string chosen = setModel is not null && AiModels.Provider(setModel) == side
            ? setModel
            : side == "claude" ? ClaudeModel : defaultModel(side);
        string level = Some(effort) ?? (side is "claude" or "chatgpt" ? Level : chatEffort(chosen));
        return new LabAiChoice(side, chosen, fit(chosen, level));
    }

    private static string? Some(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
