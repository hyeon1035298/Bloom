using System.Collections.Generic;

namespace Bloom.Board.Charts;

/// One area series: its points and its bands (more than one only for a single series with missing values).
internal sealed record AreaSeriesPlan(int Index, string Category, int ColorIndex, IReadOnlyList<AreaPoint> Points, IReadOnlyList<AreaBand> Bands);
