using System;
using System.Collections.Generic;

namespace Bloom.Ui;

/// The edge of a resized window can meet a block's edge.
internal static class HomeSnap
{
    public const double Near = 8, WindowNear = 10;

    /// The one of `lines` nearest to `at`; null: none is within `near`.
    public static double? Nearest(double at, IEnumerable<double> lines, double near = Near)
    {
        double? nearest = null;
        foreach (double line in lines)
            if (Math.Abs(line - at) <= near && (nearest is not { } before || Math.Abs(line - at) < Math.Abs(before - at))) nearest = line;
        return nearest;
    }
}
