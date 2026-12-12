using System.Collections.Generic;

namespace Bloom.Board.Charts;

/// One named group of dots with its colour.
internal sealed record ScatterSetPlan(int Index, string Name, int ColorIndex, IReadOnlyList<ScatterPointPlan> Points);
