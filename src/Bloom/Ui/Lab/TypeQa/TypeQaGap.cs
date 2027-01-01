namespace Bloom.Ui;

/// The room the report measured between two letters next to each other: their indexes, the empty width in pixels as the
/// report has it (an average over the letters' height, so not the distance of their boxes) and the verdict on it.
internal sealed record TypeQaGap(int Left, int Right, double Room, string Verdict)
{
    public bool Open => Verdict is not (TypeQaVerdict.Pass or TypeQaVerdict.Measured);
}
