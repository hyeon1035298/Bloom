namespace Bloom.Ui;

/// What a key cap lies on, which decides how it is told apart from it (Keys.Cap).
internal enum KeyTone
{
    /// A row, a card, a menu: a tile (lifted while its row is chosen: SelectedTone).
    Plain,

    /// The window itself, in the footer: a small control of the window (Palette.Chip).
    Raised,

    /// A tile-coloured button: one step past its fill.
    OnTile,

    /// The accent button: the button's ink, thin.
    OnAccent,
}
