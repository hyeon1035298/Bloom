using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Board.Charts;
using Bloom.Board.OpenUi;

namespace Bloom.Ui.Board;

/// One of the nine charts of a live card as a single element: its layout comes from Bloom.Board.Charts (numbers only)
/// and it draws those numbers into its own DrawingContext, so a card holds one element per chart however many marks it
/// has. The height follows the width. It draws again only when its props, its width or the style change, has no timer
/// and no animation, and shows a tooltip for the mark under the pointer. A screen reader gets its kind, axis names
/// and series names.
internal sealed partial class LiveCardChart : FrameworkElement, IStyled
{
    /// The width taken when the parent gives no limit.
    private const double UnboundedWidth = 320;

    private readonly string kind;
    private readonly List<LiveCardChartHit> hits = [];
    private readonly ToolTip tip = new() { Placement = PlacementMode.Mouse };
    private IReadOnlyDictionary<string, OpenUiValue> props;
    private object? plan;
    private double planWidth;
    private LiveCardChartHit? shown;

    /// A chart of the component `node` (one of LiveCardControls.DataParts that is not Table).
    public LiveCardChart(OpenUiNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        kind = node.Type;
        props = node.Props;
        SnapsToDevicePixels = true;
    }

    /// The component this draws.
    public string Kind => kind;

    /// Takes the props of `node` (a later evaluation of the same component). True when it is a chart of this kind; it is
    /// drawn again only if its data is not the one it already shows.
    public bool Show(OpenUiNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (node.Type != kind) return false;
        if (ChartInput.Same(props, node.Props)) return true;
        props = node.Props;
        plan = null;
        InvalidateMeasure();
        InvalidateVisual();
        return true;
    }

    /// The theme, the accent or the style changed.
    public void Restyle() => InvalidateVisual();

    /// The tooltip of the mark at `point` (the chart's own coordinates), null where there is none. QA reads it, since a
    /// capture run sends no pointer.
    internal string? TooltipAt(Point point) => hits.LastOrDefault(h => h.Area.FillContains(point))?.Text;

    protected override Size MeasureOverride(Size availableSize)
    {
        double width = double.IsFinite(availableSize.Width) ? availableSize.Width : UnboundedWidth;
        Layout(width);
        return new Size(width, HeightOf(plan));
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);
        hits.Clear();
        if (ActualWidth <= 0) return;
        Layout(ActualWidth);
        var ink = new LiveCardChartInk(PixelsPerDip);
        switch (plan)
        {
            case BarChartPlan p:
                DrawBar(drawingContext, p, ink);
                break;
            case HorizontalBarChartPlan p:
                DrawHorizontalBar(drawingContext, p, ink);
                break;
            case LineChartPlan p:
                DrawLine(drawingContext, p, ink);
                break;
            case AreaChartPlan p:
                DrawArea(drawingContext, p, ink);
                break;
            case ScatterChartPlan p:
                DrawScatter(drawingContext, p, ink);
                break;
            case PieChartPlan p:
                DrawPie(drawingContext, p, ink);
                break;
            case SingleStackedBarPlan p:
                DrawSingleStackedBar(drawingContext, p, ink);
                break;
            case RadialChartPlan p:
                DrawRadial(drawingContext, p, ink);
                break;
            case RadarChartPlan p:
                DrawRadar(drawingContext, p, ink);
                break;
        }
    }

    /// Only the marks take the pointer (for their tooltips); a press anywhere else reaches what the card sits on.
    protected override HitTestResult? HitTestCore(PointHitTestParameters hitTestParameters) =>
        hits.Any(h => h.Area.FillContains(hitTestParameters.HitPoint)) ? new PointHitTestResult(this, hitTestParameters.HitPoint) : null;

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var point = e.GetPosition(this);
        var hit = hits.LastOrDefault(h => h.Area.FillContains(point));
        if (ReferenceEquals(hit, shown)) return;
        shown = hit;
        tip.IsOpen = false;
        if (hit is null) return;
        tip.Content = hit.Text;
        tip.IsOpen = true;
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        shown = null;
        tip.IsOpen = false;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new ChartPeer(this);

    private double PixelsPerDip => VisualTreeHelper.GetDpi(this).PixelsPerDip;

    /// The plan for `width`, made again only when the width or the data changed.
    private void Layout(double width)
    {
        width = Math.Max(1, Math.Floor(width));
        if (plan is not null && planWidth == width) return;
        double ppd = PixelsPerDip;
        Func<string, double> measure = text => LiveCardChartText.Width(text, LiveCardChartText.Small, ppd);
        plan = kind switch
        {
            "BarChart" => BarChartLayout.Build(props, width, measure),
            "HorizontalBarChart" => HorizontalBarChartLayout.Build(props, width, measure),
            "LineChart" => LineChartLayout.Build(props, width, measure),
            "AreaChart" => AreaChartLayout.Build(props, width, measure),
            "ScatterChart" => ScatterChartLayout.Build(props, width, measure),
            "PieChart" => PieChartLayout.Build(props, width),
            "SingleStackedBarChart" => SingleStackedBarLayout.Build(props, width),
            "RadialChart" => RadialChartLayout.Build(props, width),
            "RadarChart" => RadarChartLayout.Build(props, width, measure),
            _ => throw new InvalidOperationException(kind + " is not a chart"),
        };
        planWidth = width;
    }

    private static double HeightOf(object? plan) => plan switch
    {
        BarChartPlan p => p.Height,
        HorizontalBarChartPlan p => p.Height,
        LineChartPlan p => p.Height,
        AreaChartPlan p => p.Height,
        ScatterChartPlan p => p.Height,
        PieChartPlan p => p.Height,
        SingleStackedBarPlan p => p.Height,
        RadialChartPlan p => p.Height,
        RadarChartPlan p => p.Height,
        _ => 0,
    };

    /// What a screen reader says: the kind of chart, the axis names, then the series (or datasets) names.
    private string AutomationName()
    {
        var parts = new List<string> { LiveCardControls.PartName(kind) };
        foreach (string axis in new[] { "yLabel", "xLabel" })
            if (ChartInput.AxisTitle(ChartInput.Get(props, axis)) is { Length: > 0 } title) parts.Add(title);
        bool scatter = kind == "ScatterChart";
        foreach (var item in ChartInput.Items(ChartInput.Get(props, scatter ? "datasets" : "series")))
            if (ChartInput.Text(ChartInput.Get(ChartInput.Props(item), scatter ? "name" : "category")) is { Length: > 0 } name) parts.Add(name);
        return string.Join(", ", parts);
    }

    private sealed class ChartPeer(LiveCardChart owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Image;

        protected override string GetClassNameCore() => "Chart";

        protected override string GetNameCore() => owner.AutomationName();
    }
}
