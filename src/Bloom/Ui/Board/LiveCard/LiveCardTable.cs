using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Board.Charts;
using Bloom.Board.OpenUi;

namespace Bloom.Ui.Board;

/// A live card's Table as one element: the layout (column widths, the page) comes from Bloom.Board.Charts, the header and
/// every cell of plain text are drawn straight into its DrawingContext, and only a cell that holds a component (a button,
/// a progress bar, a swatch) is a child control. Ten rows show at a time; past ten there is a pager at the bottom right
/// (이전, 1 / 3, 다음). The header is a small dim line over a rule, the rows are separated by fine rules, numbers sit
/// at the right of their column, and a long text wraps inside its cell.
internal sealed class LiveCardTable : Panel, IStyled
{
    /// The width taken when the parent gives no limit.
    private const double UnboundedWidth = 360;

    /// Room right of a cell's text, above and below a row's content, under the header's words.
    private const double CellPadRight = 8, RowPad = 5, HeaderPad = 5;

    /// The pager: its buttons' side, the room above it.
    private const double PagerButton = 22, PagerGap = 6, PagerSpace = 6;

    /// Segoe Fluent Icons' left and right chevrons.
    private const char ChevronLeft = '', ChevronRight = '';

    private readonly Func<OpenUiNode, FrameworkElement> build;
    private readonly FrameworkElement back, next;
    private readonly TextBlock pageLabel;
    private IReadOnlyDictionary<string, OpenUiValue> props;
    private TablePlan? plan;
    private double planWidth;
    private int page;
    private bool stale = true;
    private double headerHeight, pagerTop;
    private readonly List<DrawnRow> rows = [];
    private FormattedText[] headers = [];

    /// `build` makes the control for a cell that is a component (the card's own Build).
    public LiveCardTable(OpenUiNode node, Func<OpenUiNode, FrameworkElement> build)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(build);
        this.build = build;
        props = node.Props;
        SnapsToDevicePixels = true;
        back = Turn(ChevronLeft, Tr("이전 쪽", "Previous page"), -1);
        next = Turn(ChevronRight, Tr("다음 쪽", "Next page"), 1);
        pageLabel = Theme.T("", LiveCardChartText.Small, Theme.P.TextDim, Theme.Regular, false);
        pageLabel.VerticalAlignment = VerticalAlignment.Center;
    }

    /// Takes the props of `node` (a later evaluation of the same Table). It is drawn again only if its data is not the
    /// one it already shows.
    public bool Show(OpenUiNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (node.Type != "Table") return false;
        if (ChartInput.Same(props, node.Props)) return true;
        props = node.Props;
        stale = true;
        InvalidateMeasure();
        InvalidateVisual();
        return true;
    }

    /// The theme, the accent or the style changed.
    public void Restyle() => InvalidateVisual();

    protected override Size MeasureOverride(Size availableSize)
    {
        double width = Math.Max(1, Math.Floor(double.IsFinite(availableSize.Width) ? availableSize.Width : UnboundedWidth));
        double ppd = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        Func<string, double> measure = text => LiveCardChartText.Width(text, LiveCardChartText.Body, ppd);
        plan = TableLayout.Build(props, width, measure, page);
        planWidth = width;
        page = plan.Page;
        if (stale) Rebuild();

        headers = new FormattedText[plan.Columns.Count];
        headerHeight = 0;
        for (int c = 0; c < headers.Length; c++)
        {
            headers[c] = Words(plan.Columns[c].Label, LiveCardChartText.Small, Theme.P.TextDim, plan.Columns[c], ppd);
            headerHeight = Math.Max(headerHeight, headers[c].Height);
        }
        headerHeight += HeaderPad;

        double y = headerHeight;
        foreach (var row in rows)
        {
            double content = 0;
            foreach (var cell in row.Cells)
            {
                var column = plan.Columns[cell.Column];
                double room = Math.Max(1, column.Width - CellPadRight);
                if (cell.Child is { } child)
                {
                    child.Measure(new Size(room, double.PositiveInfinity));
                    content = Math.Max(content, child.DesiredSize.Height);
                }
                else if (cell.Text.Length > 0)
                {
                    cell.Drawn = Words(cell.Text, LiveCardChartText.Body, Theme.P.Text, column, ppd);
                    content = Math.Max(content, cell.Drawn.Height);
                }
            }
            row.Top = y;
            row.Height = content + (2 * RowPad);
            y += row.Height;
        }

        pagerTop = y + PagerSpace;
        if (plan.ShowPager)
        {
            pageLabel.Text = plan.PageLabel;
            pageLabel.Measure(new Size(width, PagerButton));
            back.Measure(new Size(PagerButton, PagerButton));
            next.Measure(new Size(PagerButton, PagerButton));
            y = pagerTop + PagerButton;
        }
        return new Size(width, y);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (plan is null) return finalSize;
        foreach (var row in rows)
        {
            foreach (var cell in row.Cells)
            {
                if (cell.Child is not { } child) continue;
                var column = plan.Columns[cell.Column];
                double room = Math.Max(1, column.Width - CellPadRight);
                double left = column.X + (column.Align == "right" ? Math.Max(0, room - child.DesiredSize.Width) : 0);
                child.Arrange(new Rect(left, row.Top + RowPad, Math.Min(room, child.DesiredSize.Width), child.DesiredSize.Height));
            }
        }
        if (plan.ShowPager)
        {
            double right = finalSize.Width;
            next.Arrange(new Rect(right - PagerButton, pagerTop, PagerButton, PagerButton));
            right -= PagerButton + PagerGap;
            pageLabel.Arrange(new Rect(right - pageLabel.DesiredSize.Width, pagerTop, pageLabel.DesiredSize.Width, PagerButton));
            right -= pageLabel.DesiredSize.Width + PagerGap;
            back.Arrange(new Rect(right - PagerButton, pagerTop, PagerButton, PagerButton));
        }
        return finalSize;
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (plan is null) return;
        var rule = new Pen(Theme.P.Rule, 1);
        var edge = new Pen(Theme.P.Edge, 1);
        for (int c = 0; c < headers.Length; c++) dc.DrawText(headers[c], new Point(plan.Columns[c].X, 0));
        dc.DrawLine(edge, new Point(0, headerHeight - 0.5), new Point(planWidth, headerHeight - 0.5));
        for (int r = 0; r < rows.Count; r++)
        {
            var row = rows[r];
            foreach (var cell in row.Cells)
                if (cell.Drawn is { } words) dc.DrawText(words, new Point(plan.Columns[cell.Column].X, row.Top + RowPad));
            if (r < rows.Count - 1) dc.DrawLine(rule, new Point(0, row.Top + row.Height - 0.5), new Point(planWidth, row.Top + row.Height - 0.5));
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new TablePeer(this);

    /// The words of one cell or header, wrapped to its column and aligned as the column is.
    private static FormattedText Words(string text, double size, Brush ink, TableColumnPlan column, double pixelsPerDip)
    {
        double room = Math.Max(1, column.Width - CellPadRight);
        var words = LiveCardChartText.Make(text, size, ink, pixelsPerDip, room);
        words.TextAlignment = column.Align == "right" ? TextAlignment.Right : TextAlignment.Left;
        return words;
    }

    /// Takes the cells of the page shown from the data: text for plain values, a control for each component.
    private void Rebuild()
    {
        stale = false;
        Children.Clear();
        rows.Clear();
        if (plan is null) return;
        var columns = ChartInput.Items(ChartInput.Get(props, "columns"));
        for (int r = plan.StartRow; r < plan.EndRow; r++)
        {
            var row = new DrawnRow();
            for (int c = 0; c < plan.Columns.Count; c++)
            {
                var data = ChartInput.Items(ChartInput.Get(ChartInput.Props(columns[c]), "data"));
                var value = r < data.Count ? data[r] : OpenUiValue.Null;
                if (value.Kind == OpenUiValueKind.Node)
                {
                    var child = build(value.Node!);
                    Children.Add(child);
                    row.Cells.Add(new DrawnCell(c, "", child));
                }
                else
                {
                    row.Cells.Add(new DrawnCell(c, TextOf(value), null));
                }
            }
            rows.Add(row);
        }
        if (plan.ShowPager)
        {
            Children.Add(back);
            Children.Add(pageLabel);
            Children.Add(next);
        }
        BoardPanelKit.SetEnabled(back, plan.HasPrev);
        BoardPanelKit.SetEnabled(next, plan.HasNext);
    }

    /// The words a plain cell shows: a number as the charts write numbers, a string as it is.
    private static string TextOf(OpenUiValue value) => value.Kind switch
    {
        OpenUiValueKind.Number => ChartNumbers.Value(value.Number),
        OpenUiValueKind.String => value.Text!,
        OpenUiValueKind.Boolean => value.Boolean ? "true" : "false",
        OpenUiValueKind.Object => ChartInput.Get(value.Fields, "text").AsString() ?? "",
        _ => "",
    };

    /// A pager button: a chevron in an outlined square, `name` its tooltip and what a screen reader says; pressing it (or
    /// invoking it through UI Automation) turns the page by `step`.
    private InvokeBorder Turn(char glyph, string name, int step)
    {
        void Press() => GoTo(page + step);
        var button = new InvokeBorder(Press)
        {
            Width = PagerButton,
            Height = PagerButton,
            CornerRadius = Radii.Control(7, PagerButton),
            BorderThickness = new Thickness(1),
            BorderBrush = Theme.P.Edge,
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand,
            Child = Theme.Glyph(glyph, 9, Theme.P.TextDim),
            ToolTip = name,
            VerticalAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetName(button, name);
        button.MouseEnter += (_, _) => button.Background = Theme.P.Hover;
        button.MouseLeave += (_, _) => button.Background = Brushes.Transparent;
        button.MouseLeftButtonUp += (_, e) =>
        {
            Press();
            e.Handled = true;
        };
        return LiveCardControls.KeepPress(button);
    }

    private void GoTo(int target)
    {
        if (plan is null) return;
        int clamped = Math.Clamp(target, 0, plan.PageCount - 1);
        if (clamped == page) return;
        page = clamped;
        stale = true;
        InvalidateMeasure();
        InvalidateVisual();
    }

    private sealed class DrawnRow
    {
        public List<DrawnCell> Cells { get; } = [];

        public double Top { get; set; }

        public double Height { get; set; }
    }

    private sealed class DrawnCell(int column, string text, FrameworkElement? child)
    {
        public int Column { get; } = column;

        public string Text { get; } = text;

        public FrameworkElement? Child { get; } = child;

        public FormattedText? Drawn { get; set; }
    }

    private sealed class TablePeer(LiveCardTable owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group;

        protected override string GetClassNameCore() => "Table";

        protected override string GetNameCore()
        {
            var parts = new List<string> { LiveCardControls.PartName("Table") };
            foreach (var column in ChartInput.Items(ChartInput.Get(owner.props, "columns")))
                if (ChartInput.Text(ChartInput.Get(ChartInput.Props(column), "label")) is { Length: > 0 } label) parts.Add(label);
            return string.Join(", ", parts);
        }
    }
}
