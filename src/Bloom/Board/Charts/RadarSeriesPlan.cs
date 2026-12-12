using System.Collections.Generic;

namespace Bloom.Board.Charts;

/// One radar series: a vertex per axis.
internal sealed record RadarSeriesPlan(int Index, string Category, int ColorIndex, IReadOnlyList<RadarVertex> Vertices);
