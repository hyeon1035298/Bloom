namespace Bloom.Board.OpenUi;

/// One token: its kind, the text of a name or string, the value of a number, and its offset in the source (used to
/// cut a statement's own text out for the edit merge).
internal readonly record struct OpenUiToken(OpenUiTokenKind Kind, string Text = "", double Number = 0, int Start = -1);
