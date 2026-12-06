namespace Bloom.Lab;

/// One glyph as type-qa cut it: reading-order index (1-based, the number on the report's segmentation board), its
/// character from the text (null when unknown), its text line, its box in image pixels (X1, Y1 exclusive), the line's
/// baseline, x-height and cap heights under its centre (null where the line has none), the point it scales about and
/// its coverage mask (a grey PNG the size of the box).
internal sealed record TypeQaPiece(
    int Index,
    string? Char,
    int Line,
    bool SpaceBefore,
    int X0,
    int Y0,
    int X1,
    int Y1,
    double? Baseline,
    double? XHeight,
    double? Cap,
    double AnchorX,
    double AnchorY,
    string Mask)
{
    public int Width => X1 - X0;
    public int Height => Y1 - Y0;
}
