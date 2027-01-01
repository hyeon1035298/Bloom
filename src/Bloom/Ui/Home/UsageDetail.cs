using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Bloom.Ai;
using Bloom.App;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// A limit belongs to the selected account; local token logs belong to its provider, not to a login.
internal sealed partial class UsageDetail : DockPanel
{
    private const int Within = 8, Gutter = 18, Section = 32;
    internal static double Side => UiStyle.Key == UiStyle.GlassKey ? HomePlate.Pad : 0;
    private readonly string? kind;
    private readonly Border title = new();
    private readonly Border limit = new();
    private readonly InvokeBorder account;
    private readonly Border totals = new() { Margin = new Thickness(0, Gutter, 0, 0) };
    private readonly Border cost = new() { Margin = new Thickness(0, Section, 0, 0) };
    private readonly Border empty = new();
    private readonly Grid history = new();
    private readonly RowDefinition costRow = new(), activityRow = new();
    private readonly DockPanel heading = new() { Margin = new Thickness(0, Section - 3, 0, 4) };
    private TokenActivity? costPlot;
    private readonly TokenActivity activity;
    private readonly Segmented choose;
    private TokenLedger? shown;

    private readonly bool countTokens;
    private (bool Left, string Logo, string Gauge) appearance;
    private static (bool, string, string) Appearance => (Settings.Current.UsageLeft, Settings.Current.UsageLogo, Settings.Current.GaugeShape);

    public UsageDetail(UsageSays reading, bool countTokens, ActivityPeriod period, Action<ActivityPeriod> pick, Action open)
    {
        var p = Theme.P;
        Margin = new Thickness(Side, 10, Side, 0);
        kind = (reading.Kind ?? reading.Id) switch
        {
            AiAccounts.DefaultClaude => AiAccounts.DefaultClaude,
            AiAccounts.DefaultChatGpt => AiAccounts.DefaultChatGpt,
            AiAccounts.DefaultGemini => AiAccounts.DefaultGemini,
            _ => null,
        };
        this.countTokens = countTokens;
        SetDock(title, Dock.Top);
        Children.Add(title);
        var band = new Grid { Margin = new Thickness(0, 14, 0, 0) };
        band.ColumnDefinitions.Add(new() { Width = new GridLength(62, GridUnitType.Star) });
        band.ColumnDefinitions.Add(new() { Width = new GridLength(Section) });
        band.ColumnDefinitions.Add(new() { Width = new GridLength(38, GridUnitType.Star) });
        var summary = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        summary.Children.Add(limit);
        summary.Children.Add(totals);
        band.Children.Add(summary);
        account = new InvokeBorder(open)
        {
            Background = UiStyle.Lit ? LiquidLight.Island(p.Dark) : p.Card,
            CornerRadius = new CornerRadius(18),
            BorderThickness = new Thickness(1),
            BorderBrush = UiStyle.Lit ? LiquidLight.Rim(p.Dark) : p.CardLine,
            Padding = new Thickness(17, 12, 17, 12),
        };
        account.TakePointer();
        account.TakeKeyboard();
        Grid.SetColumn(account, 2);
        band.Children.Add(account);
        SetDock(band, Dock.Top);
        SetDock(empty, Dock.Top);
        Children.Add(band);
        Children.Add(empty);
        Children.Add(history);
        history.RowDefinitions.Add(costRow);
        history.RowDefinitions.Add(new() { Height = GridLength.Auto });
        history.RowDefinitions.Add(activityRow);
        history.SizeChanged += (_, _) => FitPlots();
        history.Children.Add(cost);
        activity = new TokenActivity(period);
        choose = new Segmented(new[]
        {
            (nameof(ActivityPeriod.Daily), Tr("일간", "Daily")),
            (nameof(ActivityPeriod.Weekly), Tr("주간", "Weekly")),
            (nameof(ActivityPeriod.Cumulative), Tr("누적", "Cumulative")),
        }, period.ToString(), form: SegmentedForm.Chips)
        { Margin = new Thickness(0, 0, -6, -6) };
        choose.Picked += key =>
        {
            var next = Enum.Parse<ActivityPeriod>(key);
            pick(next);
            activity.Change(next);
        };
        choose.TakeKeyboard(arrows: true);
        var label = Tr("토큰 활동", "Token activity");
        AutomationProperties.SetName(choose, label);
        DockPanel.SetDock(choose, Dock.Right);
        heading.Children.Add(choose);
        heading.Children.Add(Theme.Label(label, 15, p.Text, Theme.Semi, ellipsis: true));
        Grid.SetRow(heading, 1);
        Grid.SetRow(activity, 2);
        history.Children.Add(heading);
        history.Children.Add(activity);
        RefreshReading(reading);
        if (countTokens && kind is not null)
        {
            Loaded += (_, _) =>
            {
                TokenStats.Updated += RefreshLogs;
                if (!Demo.On) TokenStats.Look();
                RefreshLogs();
            };
            Unloaded += (_, _) => TokenStats.Updated -= RefreshLogs;
        }
        else NoHistory(!countTokens
            ? Tr("내역을 보려면 홈에서 토큰 사용량을 켜세요.", "Turn on token usage in Home to see the breakdown.")
            : Tr("이 기간의 기록이 없습니다", "No logs for this period"));
    }

    private void FitPlots()
    {
        if (costPlot is not { ActualWidth: > 0 }) return;
        // Grow the calendar first, then the cost bars. Neither chart sets a new minimum on shrink.
        double daily = activity.DailyHeight(history.ActualWidth);
        double extra = history.ActualHeight - heading.DesiredSize.Height - daily;
        double limit = cost.Margin.Top + costPlot.Margin.Top + TokenSheet.PlotLimit(costPlot.ActualWidth) + costPlot.Margin.Bottom;
        costRow.MaxHeight = Math.Max(cost.DesiredSize.Height, Math.Min(limit, extra));
        activityRow.MaxHeight = daily;
    }

    public bool TryResume(bool countTokens, ActivityPeriod period)
    {
        if (this.countTokens != countTokens || appearance != Appearance) return false;
        string key = period.ToString();
        if (choose.Value != key)
        {
            choose.Set(key);
            activity.Change(period);
        }
        // Refresh before reattachment. A quick round trip can cancel both Unloaded and Loaded.
        if (countTokens && kind is not null) ShowLogs(kind);
        return true;
    }

    private void NoHistory(string message)
    {
        if (empty.Visibility == Visibility.Visible && empty.Child is TextBlock previous && previous.Text == message) return;
        history.Visibility = totals.Visibility = Visibility.Collapsed;
        empty.Visibility = Visibility.Visible;
        var words = Theme.T(message, 14, Theme.P.TextDim, ellipsis: false);
        words.TextWrapping = TextWrapping.Wrap;
        words.Margin = new Thickness(0, Section, 0, 0);
        empty.Child = words;
    }

    private void RefreshLogs()
    {
        if (IsLoaded && kind is not null) ShowLogs(kind);
    }

    private void ShowLogs(string kind)
    {
        var ledger = TokenStats.Ledger(kind, out bool anyCalls);
        if (ledger.Total == 0)
        {
            if (shown is not null)
            {
                shown = null;
                totals.Child = cost.Child = null;
                costPlot = null;
                activity.SetDays([]);
            }
            bool counting = !anyCalls && (TokenStats.Indexing is not null || TokenStats.Counted is null);
            string? reason = TokenViews.Nothing(TokenView.Empty(TokenPeriod.All), TokenStats.NoLogs, counting);
            NoHistory(reason ?? Tr("이 기간의 기록이 없습니다", "No logs for this period"));
            return;
        }
        // The immutable ledger changes with the sums, prices, clock and time zone.
        if (ReferenceEquals(shown, ledger)) return;
        shown = ledger;
        history.Visibility = totals.Visibility = Visibility.Visible;
        empty.Visibility = Visibility.Collapsed;
        totals.Child = TokenTotals(ledger);
        cost.Child = Estimate(ledger);
        activity.SetDays(ledger.Days);
    }

    public void RefreshReading(UsageSays reading)
    {
        appearance = Appearance;
        var p = Theme.P;
        var name = new DockPanel { Height = 24, ToolTip = reading.Tip };
        var mark = UsageParts.Mark(reading, 23);
        mark.Margin = new Thickness(0, 0, 9, 0);
        name.Children.Add(mark);
        if (reading.Age is not null)
        {
            var age = Theme.Label(reading.Age, 12, p.TextDim);
            age.ToolTip = reading.AgeTip;
            DockPanel.SetDock(age, Dock.Right);
            name.Children.Add(age);
        }
        name.Children.Add(Theme.Label(reading.Title, 18, p.Text, Theme.Semi, ellipsis: true));
        title.Child = name;
        var page = reading.Page!;
        var main = page.Main;
        var lines = new StackPanel { ToolTip = main.Tip };
        lines.Children.Add(Pair(main.Label, main.Resets, 20));
        var row = new DockPanel { Height = 41, Margin = new Thickness(0, 4, 0, Within) };
        bool left = Settings.Current.UsageLeft;
        string remaining = Tr("남음", "remaining"), used = Tr("사용", "used");
        var other = Theme.Label((100 - Math.Round(main.Share * 100)).ToString("0", Lang.Culture) + "% " + (left ? used : remaining), 13, p.TextDim, Theme.Medium);
        other.Height = 23;
        other.VerticalAlignment = VerticalAlignment.Bottom;
        DockPanel.SetDock(other, Dock.Right);
        row.Children.Add(other);
        var number = Figure(main.Percent + "%", 34);
        number.Margin = new Thickness(0, 0, Within, 0);
        row.Children.Add(number);
        var counted = Theme.Label(left ? remaining : used, 14, p.TextDim, Theme.Medium, ellipsis: true);
        counted.Height = 23;
        counted.VerticalAlignment = VerticalAlignment.Bottom;
        row.Children.Add(counted);
        lines.Children.Add(row);
        lines.Children.Add(new GaugeBar(8, 8) { Fill = LiquidLight.Reading(main), Share = main.Share });
        limit.Child = lines;
        limit.Opacity = reading.Stale && !p.ContrastTheme ? .75 : 1;

        string edit = Tr("AI 계정", "AI Accounts");
        account.ToolTip = edit + "\n" + reading.Tip;
        AutomationProperties.SetName(account, edit + " " + reading.Name);
        var face = new DockPanel();
        var top = new DockPanel { Height = 20 };
        var gear = Theme.Glyph(G.Settings, 15, p.TextDim);
        DockPanel.SetDock(gear, Dock.Right);
        top.Children.Add(gear);
        top.Children.Add(Theme.Label(reading.Plan is not null ? Tr("요금제", "Plan") : Tr("계정", "Accounts"), 14, p.Text, Theme.Semi));
        DockPanel.SetDock(top, Dock.Top);
        face.Children.Add(top);
        var plan = Figure(reading.Plan ?? reading.Name, 22);
        plan.Height = 30;
        plan.Margin = new Thickness(0, 4, 0, 4);
        DockPanel.SetDock(plan, Dock.Top);
        face.Children.Add(plan);
        var extra = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom };
        foreach (var say in page.Others.Take(2))
        {
            var line = Pair(say.Short, say.Percent + "%", 23, secondary: true);
            line.ToolTip = say.Tip;
            extra.Children.Add(line);
        }
        if (extra.Children.Count == 0)
        {
            var who = Theme.Label(reading.Who ?? edit, 13, p.TextDim, Theme.Medium, ellipsis: true);
            who.Height = 24;
            extra.Children.Add(who);
        }
        face.Children.Add(extra);
        account.Child = face;
    }

    private static TextBlock Figure(string number, double size)
    {
        var label = Theme.Label(number, size, Theme.P.Text, Theme.Semi, ellipsis: true);
        Typography.SetNumeralAlignment(label, FontNumeralAlignment.Tabular);
        return label;
    }

    private static Grid Pair(string label, string? value, double height, bool secondary = false)
    {
        var p = Theme.P;
        var line = new Grid { Height = height };
        line.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        line.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        line.Children.Add(Theme.Label(label, secondary ? 13 : 15, secondary ? p.TextDim : p.Text, secondary ? Theme.Medium : Theme.Semi, ellipsis: true));
        if (!string.IsNullOrEmpty(value))
        {
            var right = Theme.Label(value, 13, secondary ? p.Text : p.TextDim, Theme.Medium, ellipsis: true);
            right.Margin = new Thickness(8, 0, 0, 0);
            Grid.SetColumn(right, 1);
            line.Children.Add(right);
        }
        return line;
    }
}
