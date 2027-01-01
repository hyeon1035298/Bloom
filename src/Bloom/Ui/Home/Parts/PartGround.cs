namespace Bloom.Ui;

/// What a part of a home block lies on (PartRow).
internal enum PartGround
{
    /// A plane of its own beside others.
    Tile,

    /// The block's plate, among others: its plane shows only while it is chosen or under the pointer.
    Line,

    /// The whole plate of a block it has to itself.
    Plate,
}
