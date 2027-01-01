using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Bloom.Ai;

namespace Bloom.Ui;

internal sealed partial class UsageDetail
{
    private static Grid TokenTotals(TokenLedger ledger)
    {
        string scope = Tr("토큰 합계에는 이 AI의 모든 계정이 포함됩니다.", "Token totals include all accounts for this AI.");
        var row = new Grid { ToolTip = scope };
        AutomationProperties.SetHelpText(row, scope);
        void Place(string caption, long tokens)
        {
            if (row.ColumnDefinitions.Count > 0) row.ColumnDefinitions.Add(new() { Width = new GridLength(Gutter) });
            var cell = new StackPanel { ToolTip = caption + "  " + TokenViews.Whole(tokens) + "\n" + scope };
            Grid.SetColumn(cell, row.ColumnDefinitions.Count);
            row.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
            var label = Theme.Label(caption, 13, Theme.P.TextDim, Theme.Medium, ellipsis: true);
            label.Height = 17;
            cell.Children.Add(label);
            var n = Figure(TokenViews.Count(tokens), 21);
            n.Height = 26;
            n.Margin = new Thickness(0, 4, 0, 0);
            cell.Children.Add(n);
            row.Children.Add(cell);
        }
        Place(Tr("오늘 토큰", "Today's tokens"), ledger.Latest);
        Place(Tr("30일 토큰", "30-day tokens"), ledger.Month);
        Place(Tr("전체 토큰", "Total tokens"), ledger.Total);
        return row;
    }

    private Grid Estimate(TokenLedger ledger)
    {
        var month = ledger.Days.TakeLast(30).ToArray();
        string warning = Tr("실제 청구가 아닌 참고용 환산액", "Estimate only, not a bill");
        var row = new Grid { ToolTip = warning };
        row.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star), MinWidth = 116, MaxWidth = 158 });
        row.ColumnDefinitions.Add(new() { Width = new GridLength(3.3, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star), MinWidth = 116, MaxWidth = 158 });
        void End(int column, string label, TokenEstimate estimate)
        {
            var align = column == 0 ? TextAlignment.Left : TextAlignment.Right;
            string? status = estimate.Note;
            string note = status ?? (column == 0 ? Tr("최근 30일", "Last 30 days") : Tr("환산액", "Estimated cost"));
            var block = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = estimate.Tip() + (column == 0 && status is null ? "\n" + note : "") + "\n" + warning,
            };
            if (column == 0 && status is not null) label = Tr("최근 30일", "Last 30 days") + " " + label;
            var heading = Theme.Label(label, 14, column == 0 ? Theme.P.Text : Theme.P.TextDim, Theme.Semi, ellipsis: true);
            heading.TextAlignment = align;
            heading.Height = 18;
            block.Children.Add(heading);
            var figure = Figure(estimate.Compact, 21);
            figure.Height = 30;
            figure.TextAlignment = align;
            block.Children.Add(figure);
            var detail = Theme.Label(note, 12, Theme.P.TextDim, ellipsis: true);
            detail.TextAlignment = align;
            detail.Height = 17;
            block.Children.Add(detail);
            Grid.SetColumn(block, column);
            row.Children.Add(block);
        }
        End(0, Tr("환산액", "Estimated cost"), TokenEstimate.Of(month));
        var bars = new TokenActivity(ActivityPeriod.Cost) { Margin = new Thickness(0, 2, 0, 2) };
        costPlot = bars;
        bars.SizeChanged += (_, e) => { if (e.WidthChanged) FitPlots(); };
        bars.SetDays(month);
        Grid.SetColumn(bars, 1);
        row.Children.Add(bars);
        End(2, Tr("오늘", "Today"), TokenEstimate.Of(month[^1]));
        return row;
    }
}
