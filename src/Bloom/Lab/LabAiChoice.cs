namespace Bloom.Lab;

/// Which model a session asks: a provider key, its model id and an effort level (null: the model's own default).
internal sealed record LabAiChoice(string Provider, string Model, string? Effort)
{
    /// Nothing picked yet: the AI module fills in the settings' choice.
    public static LabAiChoice Default() => new("", "", null);
}
