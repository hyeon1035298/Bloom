using Bloom.Core;

namespace Bloom.Ai;

/// A deliberate speed choice for one local conversation. Bind it to the account and the concrete
/// model behind an alias: a change of "default" must not spend more on a different model.
internal sealed record LocalFastMode(string Account, string Model, string Resolved)
{
    /// What Fast would be for `model` in `thread`, on the account it goes on with (none: the one new chats use).
    public static LocalFastMode? Available(string model, ChatThread? thread = null)
    {
        model = AiModels.Normalize(model);
        var account = ChatSides.AccountFor(thread, model);
        if (AiModels.GptSlug(model) is { } slug)
            return GptCatalog.Find(slug, account) is { SupportsFast: true } && GptCatalog.CanSetTurnSpeed()
                ? new(account.Id, model, slug) : null;

        if (AiModels.Provider(model) != "claude") return null;
        // Find also returns the recommended model for a missing entry. Never grant it a missing entry's opt-in.
        if (ClaudeCatalog.Find(model, account) is not { SupportsFast: true, Resolved.Length: > 0 } row ||
            row.Value != model && (row.IsDefault || row.Family != model)) return null;
        return new(account.Id, model, row.Resolved);
    }

    /// A withdrawn capability or changed account invalidates the choice, even if it comes back later.
    public static LocalFastMode? Current(ChatThread? thread)
    {
        if (thread?.FastMode is not { } choice) return null;
        if (thread.T3 is null && choice == Available(thread.Model, thread)) return choice;
        return thread.FastMode = null;
    }
}
