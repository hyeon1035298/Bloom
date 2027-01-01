namespace Bloom.Ui;

/// How what belongs to an upright line stands round it (LevelPlaces).
internal enum LevelForm
{
    /// Its name and its figure over it, its keys under it, all in the middle of a narrow column.
    Column,

    /// On a plate of its own that is wide enough: the line at the right, as high as the plate, the rest at the left.
    Beside,

    /// The same without a plate and without keys, in a block that is two rows high.
    Low,
}
