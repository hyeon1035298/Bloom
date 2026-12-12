using System.Collections.Generic;

namespace Bloom.Board.Charts;

/// One polygon of the web, at the tick `Value`, with where its number is written (above the centre, on the top axis).
internal sealed record RadarRing(double Value, string Text, double Radius, bool IsOuter, double LabelX, double LabelY, IReadOnlyList<ChartPoint> Points);
