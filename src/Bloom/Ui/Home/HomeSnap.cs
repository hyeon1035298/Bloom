using System;
using System.Collections.Generic;
using Bloom.Core;

namespace Bloom.Ui;

/// An edge of the launcher that is pulled holds on to the ends of the home's blocks.
internal static class HomeSnap
{
    /// How near it has to be for that, in dip.
    public const double WindowNear = 10;

    /// The one of `lines` nearest to `at`; null: none is within `near`.
    public static double? Nearest(double at, IEnumerable<double> lines, double near)
    {
        double? nearest = null;
        foreach (double line in lines)
            if (Math.Abs(line - at) <= near && (nearest is not { } before || Math.Abs(line - at) < Math.Abs(before - at))) nearest = line;
        return nearest;
    }
}
