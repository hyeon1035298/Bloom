namespace Bloom.Lab;

/// One answer of a fixed type-qa question: its value, the name and description shown, and the command-line option the
/// answer adds (empty when it adds none; "…" marks a value the user types).
internal sealed record TypeQaOption(string Value, string Label, string Description, string Flag);
