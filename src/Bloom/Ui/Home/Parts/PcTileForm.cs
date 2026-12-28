namespace Bloom.Ui;

/// How something pressed is laid out, a switch of the PC or what is done once (PcTileView).
internal enum PcTileForm
{
    /// Alone on a plate one track wide: its icon over its name, and the plate itself is lit.
    Key,

    /// Alone on a wider plate: a seat, its name over how it stands, and its switch at the end.
    Strip,

    /// Alone on a plate that is higher too: the seat over the name.
    Tall,

    /// A row beside the lines of 시스템, and one too low for two lines of words.
    Line,
    LowLine,

    /// A tile among those of 시스템, one that is narrow, with less room round its pieces, and one without a seat, too low or
    /// too narrow for that.
    Tile,
    SnugTile,
    LowTile,
}
