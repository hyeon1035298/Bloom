using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Bloom.Board.OpenUi;

namespace Bloom.Board.App;

/// The table and chart limits of Bloom's library (`traits.limits`, BloomBoardLibrary.Limits) checked when a live card is
/// written: a table or chart past one is refused with size-limit, its hint naming the limit, as is a radar chart with
/// too few axes. A pie chart's slices are not refused (the renderers draw those past the fifth as one). The renderers
/// draw only that many as well, so a state that grows a list later still stays within them.
internal static class BoardUiLimits
{
    private static readonly Lazy<IReadOnlyDictionary<string, int>> Read = new(BloomBoardLibrary.Limits);

    /// The charts that take `labels` and `series`.
    private static readonly string[] SeriesCharts = ["BarChart", "HorizontalBarChart", "LineChart", "AreaChart"];

    /// The size-limit errors of the tree `session` renders, in tree order.
    public static List<OpenUiError> Check(OpenUiSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var errors = new List<OpenUiError>();
        if (session.Root is not { } root) return errors;
        var pending = new Stack<OpenUiNode>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            var node = pending.Pop();
            CheckNode(node, errors);
            foreach (var child in node.Children().Reverse()) pending.Push(child);
        }
        return errors;
    }

    private static void CheckNode(OpenUiNode node, List<OpenUiError> errors)
    {
        void AtMost(string prop, string limit, string what)
        {
            int max = Limit(limit);
            if (Count(node, prop) > max) errors.Add(Error(node, $"{node.Type} takes at most {Number(max)} {what}."));
        }

        switch (node.Type)
        {
            case "Table":
                AtMost("columns", "tableColumns", "columns");
                int rows = Limit("tableRows");
                if (OpenUiNode.NodesIn(node.Prop("columns")).Any(col => Count(col, "data") > rows)) errors.Add(Error(node, $"Table takes at most {Number(rows)} rows."));
                break;
            case var chart when SeriesCharts.Contains(chart):
                AtMost("labels", "chartLabels", "labels");
                AtMost("series", "chartSeries", "series");
                break;
            case "RadialChart":
                AtMost("values", "radialBars", "values");
                break;
            case "RadarChart":
                int fewest = Limit("radarAxesMin");
                if (Count(node, "labels") < fewest) errors.Add(Error(node, $"RadarChart takes at least {Number(fewest)} labels (one axis each)."));
                AtMost("labels", "radarAxes", "labels");
                AtMost("series", "radarSeries", "series");
                break;
            case "ScatterChart":
                AtMost("datasets", "chartSeries", "datasets");
                int points = Limit("scatterPoints");
                if (OpenUiNode.NodesIn(node.Prop("datasets")).Sum(set => Count(set, "points")) > points)
                    errors.Add(Error(node, $"ScatterChart takes at most {Number(points)} points in all."));
                break;
        }
    }

    private static int Count(OpenUiNode node, string prop) => node.Prop(prop) is { Kind: OpenUiValueKind.Array } list ? list.Items.Count : 0;

    private static int Limit(string name) => Read.Value.TryGetValue(name, out int n) ? n : int.MaxValue;

    private static string Number(int n) => n.ToString(CultureInfo.InvariantCulture);

    private static OpenUiError Error(OpenUiNode node, string hint) =>
        new(OpenUiErrorCodes.SourceParser, OpenUiErrorCodes.SizeLimit, $"{node.Type} is past the library's limit.", node.StatementId, node.Type, Hint: hint);
}
