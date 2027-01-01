namespace Bloom.Core;

/// Why a pulled line does not go on, or who gives instead of the block next to it.
internal enum HomeStop
{
    None,

    /// The block over the line, or left or right of it, is at its least; for the lower edge of a single block one that ends on
    /// the same line.
    Above,
    Level,
    Left,
    Right,

    /// A block is as high as they get.
    Highest,

    /// All below are at their least, so the home gets longer.
    Longer,

    /// The block next to the line is at its least and the one behind it gives.
    PastBelow,
    PastAbove,
    PastRight,
    PastLeft,
}
