using System;

namespace Bloom.Ocr;

/// Which sides of a picked area a handle moves: one for an edge, two for a corner.
[Flags]
internal enum AreaGrip
{
    None = 0,
    Left = 1,
    Top = 2,
    Right = 4,
    Bottom = 8,
}
