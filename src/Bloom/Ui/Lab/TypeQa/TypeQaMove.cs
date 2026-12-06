namespace Bloom.Ui;

/// One glyph moved for a correction round: its piece index (TypeQaPiece.Index), the shift in image pixels (+x right,
/// +y down) and the scale about the piece's anchor (1 = same size).
internal sealed record TypeQaMove(int Index, double Dx, double Dy, double Scale);
