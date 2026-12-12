using System;
using System.Collections.Generic;
using System.Globalization;
using Bloom.Board.OpenUi;

namespace Bloom.Board.Charts;

/// Table(columns): columns of cells, 10 rows a page. Column widths follow what the cells need, spread over the card.
internal static class TableLayout
{
    /// The least a column gets of room and the padding around its widest cell.
    private const int MinColumnWidth = 32, CellPad = 12;

    /// What a cell that is a component adds to the width of its words (an icon, a swatch), or is worth with no words.
    private const double ButtonExtra = 16, NameExtra = 20, UnknownCell = 60;

    private sealed record Column(string Label, IReadOnlyList<OpenUiValue> Data, string Type, string Align);

    /// The plan for the props `args` at `width`, showing the 0-based `page` (clamped to the pages there are).
    public static TablePlan Build(IReadOnlyDictionary<string, OpenUiValue> args, double width, Func<string, double> measure, double page = 0)
    {
        width = ChartGeometry.SafeWidth(width);
        measure = ChartMeasure.Guard(measure);
        var rawColumns = ChartInput.Items(ChartInput.Get(args, "columns"));
        int columnCount = Math.Min(ChartLimits.TableColumns, rawColumns.Count);

        int longest = 0;
        var columns = new List<Column>(columnCount);
        for (int c = 0; c < columnCount; c++)
        {
            var props = ChartInput.Props(rawColumns[c]);
            var data = ChartInput.Items(ChartInput.Get(props, "data"));
            string type = ChartInput.Is(props, "type", "number") ? "number" : ChartInput.Is(props, "type", "action") ? "action" : "string";
            longest = Math.Max(longest, data.Count);
            columns.Add(new Column(ChartInput.Text(ChartInput.Get(props, "label")), data, type, type == "number" ? "right" : "left"));
        }

        int rowCount = Math.Min(ChartLimits.TableRows, longest), pageSize = ChartLimits.TablePageRows;
        int pageCount = Math.Max(1, (int)Math.Ceiling((double)rowCount / pageSize));
        int shown = (int)ChartGeometry.Clamp(double.IsFinite(page) ? Math.Floor(page) : 0, 0, pageCount - 1);
        int startRow = rowCount == 0 ? 0 : shown * pageSize;
        int endRow = Math.Min(rowCount, startRow + pageSize);

        var natural = new List<int>(columnCount);
        double totalNatural = 0;
        foreach (var column in columns)
        {
            double widest = Math.Ceiling(measure(column.Label));
            int limit = Math.Min(rowCount, column.Data.Count);
            for (int r = 0; r < limit; r++) widest = Math.Max(widest, Math.Ceiling(CellWidth(column.Data[r], measure)));
            int n = (int)Math.Max(MinColumnWidth, widest + CellPad);
            natural.Add(n);
            totalNatural += n;
        }

        double cumulative = 0, previousEnd = 0;
        var plans = new List<TableColumnPlan>(columnCount);
        for (int c = 0; c < columns.Count; c++)
        {
            cumulative += natural[c];
            double end = totalNatural > 0 ? ChartGeometry.Round(cumulative * width / totalNatural) : 0;
            plans.Add(new TableColumnPlan(c, columns[c].Label, columns[c].Type, columns[c].Align, natural[c], ChartGeometry.Clean(previousEnd), ChartGeometry.Clean(end - previousEnd)));
            previousEnd = end;
        }

        int pageNumber = shown + 1;
        return new TablePlan(
            width, rowCount, pageSize, pageCount, shown, pageNumber, pageNumber.ToString(CultureInfo.InvariantCulture) + " / " + pageCount.ToString(CultureInfo.InvariantCulture),
            rowCount > pageSize, shown > 0, shown + 1 < pageCount, startRow, endRow, endRow - startRow, plans);
    }

    /// The width a cell's words need: a number as it is written, a component by its text, label, name or hex.
    private static double CellWidth(OpenUiValue cell, Func<string, double> measure)
    {
        switch (cell.Kind)
        {
            case OpenUiValueKind.Number:
                return double.IsFinite(cell.Number) ? measure(ChartNumbers.Value(cell.Number)) : 0;
            case OpenUiValueKind.String:
                return measure(cell.Text!);
            case OpenUiValueKind.Boolean:
                return measure(cell.Boolean ? "true" : "false");
            case OpenUiValueKind.Object:
            case OpenUiValueKind.Node:
            case OpenUiValueKind.Array:
                var props = ChartInput.Props(cell);
                if (ChartInput.Get(props, "text").AsString() is { } text) return measure(text);
                if (ChartInput.Get(props, "label").AsString() is { } label) return measure(label) + ButtonExtra;
                if (ChartInput.Get(props, "name").AsString() is { } name) return measure(name) + NameExtra;
                if (ChartInput.Get(props, "hex").AsString() is { } hex) return measure(hex) + NameExtra;
                return UnknownCell;
            default:
                return 0;
        }
    }
}
