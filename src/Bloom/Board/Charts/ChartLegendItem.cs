namespace Bloom.Board.Charts;

/// One entry of a legend: a colour swatch and a name, placed at (X, Y) with the swatch and the text baseline given.
internal sealed record ChartLegendItem(
    int Index, string Label, int ColorIndex, double X, double Y, double SwatchX, double SwatchY, double TextX, double TextY, double Width);
