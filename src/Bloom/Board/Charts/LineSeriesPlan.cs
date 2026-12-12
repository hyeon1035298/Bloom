using System.Collections.Generic;

namespace Bloom.Board.Charts;

/// One line series: its points (for the dots and tooltips) and its polylines, one per run between missing values.
internal sealed record LineSeriesPlan(int Index, string Category, int ColorIndex, IReadOnlyList<LinePoint> Points, IReadOnlyList<IReadOnlyList<ChartPoint>> Segments);
