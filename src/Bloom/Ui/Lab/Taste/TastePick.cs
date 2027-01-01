namespace Bloom.Ui;

/// What is chosen on Extract Taste's screen: a piece by its id, a colour by its hex as the summary has it, or a font by
/// its family.
internal sealed record TastePick(TastePickKind Kind, string Key);
