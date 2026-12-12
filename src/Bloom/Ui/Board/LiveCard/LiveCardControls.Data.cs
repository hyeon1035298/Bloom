using System;
using System.Collections.Generic;
using System.Linq;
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

    /// The control for a data part (a type in DataParts); null for any other component. One that draws in place shows a
    /// later evaluation itself, so a value that feeds it (a slider's $variable) does not rebuild the card mid-drag.
    private FrameworkElement? DataPart(OpenUiNode node)
    {
        if (!DataParts.Contains(node.Type)) return null;
        if (node.Type == "Table")
        {
            var table = new LiveCardTable(node, Build);
            if (DrawsInPlace(node)) OnUpdate(node, next => table.Show(next));
            return table;
        }
        var chart = new LiveCardChart(node);
        OnUpdate(node, next => chart.Show(next));
        return chart;
    }

    /// True for a chart, and for a table with only words and numbers in its cells: one control draws any later evaluation
    /// of it, so its data is not part of the card's shape. A table cell that holds a component has a control of its own.
    private static bool DrawsInPlace(OpenUiNode node) =>
        DataParts.Contains(node.Type) && (node.Type != "Table" || !node.Children().Any(column => column.Children().Any()));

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
