namespace Bloom.Ui;

/// A corner can move two edges in one step.
[System.Flags]
internal enum HomeEdge
{
    None = 0,
    Low = 1,
    Side = 2,
    Top = 4,
    Left = 8,
    Corner = Low | Side,
    NorthWest = Top | Left,
}
