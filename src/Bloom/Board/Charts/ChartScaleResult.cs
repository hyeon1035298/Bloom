using System.Collections.Generic;

namespace Bloom.Board.Charts;

/// An axis: where it starts and ends, the step between ticks, and the tick values.
internal sealed record ChartScaleResult(double Min, double Max, double Step, IReadOnlyList<double> Ticks);
