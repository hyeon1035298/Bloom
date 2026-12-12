using System;
using System.Collections.Generic;
using Bloom.Board.OpenUi;

namespace Bloom.Board.Charts;

/// The table and chart limits of bloom-board@1.0.0 (its `traits.limits`), the one place the layouts read them from.
internal static class ChartLimits
{
    private static readonly Lazy<IReadOnlyDictionary<string, int>> Values = new(BloomBoardLibrary.Limits);

    public static int TableColumns => Of("tableColumns");

    public static int TableRows => Of("tableRows");

    public static int TablePageRows => Of("tablePageRows");

    public static int ChartSeries => Of("chartSeries");

    public static int ChartLabels => Of("chartLabels");

    public static int PieSlices => Of("pieSlices");

    public static int RadialBars => Of("radialBars");

    public static int RadarAxesMin => Of("radarAxesMin");

    public static int RadarAxes => Of("radarAxes");

    public static int RadarSeries => Of("radarSeries");

    public static int ScatterPoints => Of("scatterPoints");

    private static int Of(string name) =>
        Values.Value.TryGetValue(name, out int n) ? n : throw new InvalidOperationException("The library has no limit named " + name + ".");
}
