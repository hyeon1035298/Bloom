using System.Collections.Generic;

namespace Bloom.Board.Charts;

/// One filled band: its top edge, its bottom edge, and the polygon that goes along the top and back along the bottom.
internal sealed record AreaBand(IReadOnlyList<ChartPoint> TopPoints, IReadOnlyList<ChartPoint> BasePoints, IReadOnlyList<ChartPoint> Polygon);
