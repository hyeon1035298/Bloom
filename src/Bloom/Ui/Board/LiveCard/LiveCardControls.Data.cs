using System;
using System.Collections.Generic;
using System.Windows;
using Bloom.Board.OpenUi;

namespace Bloom.Ui.Board;

/// The data parts of a live card: Table and the nine charts, drawn from their evaluated props. A chart is one element
/// (LiveCardChart) and so is a table (LiveCardTable, with child controls only for cells that hold components).
internal sealed partial class LiveCardControls
{
    /// The components drawn here.
    internal static readonly IReadOnlySet<string> DataParts = new HashSet<string>(StringComparer.Ordinal)
    {
        "Table", "BarChart", "HorizontalBarChart", "LineChart", "AreaChart", "PieChart", "RadarChart", "RadialChart", "ScatterChart",
        "SingleStackedBarChart",
    };

    /// The control for a data part (a type in DataParts); null for any other component.
    private FrameworkElement? DataPart(OpenUiNode node) => node.Type switch
    {
        "Table" => new LiveCardTable(node, Build),
        _ when DataParts.Contains(node.Type) => new LiveCardChart(node),
        _ => null,
    };

    /// Shows `node` (a later evaluation of the same component) in `element` when `element` is a data part's control built
    /// for that type: the data parts draw again only when their data changed. False for any other element.
    internal static bool UpdateData(FrameworkElement element, OpenUiNode node) => element switch
    {
        LiveCardChart chart => chart.Show(node),
        LiveCardTable table => table.Show(node),
        _ => false,
    };

    /// What a screen reader calls a data part: the kind of chart, or the table.
    internal static string PartName(string type) => type switch
    {
        "Table" => Tr("표", "Table"),
        "BarChart" => Tr("막대 차트", "Bar chart"),
        "HorizontalBarChart" => Tr("가로 막대 차트", "Horizontal bar chart"),
        "LineChart" => Tr("선 차트", "Line chart"),
        "AreaChart" => Tr("영역 차트", "Area chart"),
        "PieChart" => Tr("원 차트", "Pie chart"),
        "SingleStackedBarChart" => Tr("누적 막대 차트", "Stacked bar chart"),
        "RadialChart" => Tr("원형 막대 차트", "Radial bar chart"),
        "RadarChart" => Tr("방사형 차트", "Radar chart"),
        "ScatterChart" => Tr("분산형 차트", "Scatter chart"),
        _ => type,
    };
}
