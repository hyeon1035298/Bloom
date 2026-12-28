namespace Bloom.Ui;

/// How the bands of a window (its header, its footer, a column at its side) part from what is between them.
/// `Lines`: by a hairline (PartLine). `Melt`: how far from a band a list that runs on past it starts to melt away, in dip
/// (EdgeFade); 0: it is cut there. `Card`: what is read between them lies on a card of its own (ContentCard).
internal sealed record StyleBands(bool Lines, double Melt, bool Card = false);
