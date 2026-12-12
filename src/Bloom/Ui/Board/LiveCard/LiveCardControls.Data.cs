using System;
using System.Collections.Generic;
using System.Windows;
using Bloom.Board.OpenUi;

namespace Bloom.Ui.Board;

/// The data parts of a live card: Table and the nine charts, drawn from their evaluated props.
internal sealed partial class LiveCardControls
{
    /// The components drawn here.
    internal static readonly IReadOnlySet<string> DataParts = new HashSet<string>(StringComparer.Ordinal)
    {
        "Table", "BarChart", "HorizontalBarChart", "LineChart", "AreaChart", "PieChart", "RadarChart", "RadialChart", "ScatterChart",
        "SingleStackedBarChart",
    };

    /// The control for a data part (a type in DataParts); null for any other component. Nothing is drawn here yet.
    private static FrameworkElement? DataPart(OpenUiNode node) => null;
}
