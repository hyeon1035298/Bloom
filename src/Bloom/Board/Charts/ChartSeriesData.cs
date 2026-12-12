using System.Collections.Generic;

namespace Bloom.Board.Charts;

/// One series as a layout reads it: its name and one value per label, null where the value is missing or not a number.
internal sealed record ChartSeriesData(string Category, IReadOnlyList<double?> Values);
