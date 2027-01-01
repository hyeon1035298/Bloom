using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Bloom.Ai;
using Bloom.App;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// A detail page next to the user's home, not a second stored home layout.
/// It consumes the same summaries as the blocks, including the user's visibility choices.
internal sealed partial class Launcher
{
    private TokenPeriod insightPeriod = TokenPeriod.Month;
    private Action? insightClock;
    private const string InsightsKeyName = "home/insights";
    private const double InsightInset = 16, InsightGap = 16;

    private static bool InsightsCountTokens => Features.Shows("tokens")
        && (Demo.On || Home.Order().Exists(w => w.On && !w.Collapsed && TokenStats.Blocks.Contains(w.Key)));

    private bool showingTokens;

    private FrameworkElement NewInsights()
    {
        showingTokens = InsightsCountTokens;
        return UsageBook();
    }

    private FrameworkElement InsightOverview()
    {
        var grid = new Grid();
        var row = new RowDefinition();
        grid.RowDefinitions.Add(row);
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(56, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(InsightGap) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44, GridUnitType.Star) });
        var reading = InsightReadings(row);
        grid.Children.Add(reading);
        var cards = new Grid();
        Grid.SetColumn(cards, 2);
        InvokeBorder? timerHead = null, timerPause = null, timerMore = null;
        string? timerId = null;
        void ShowTools()
        {
            bool pause = timerPause?.IsKeyboardFocused == true, more = timerMore?.IsKeyboardFocused == true;
            bool heading = timerHead?.IsKeyboardFocused == true;
            string? before = timerId;
            timerHead = timerPause = timerMore = null;
            timerId = null;
            insightClock = null;
            bool timer = Features.Shows("cmd:timer");
            var column = InsightCommands(timer ? Timers.WithPaused.Any() ? 6 : 9 : 11, timer);
            if (timer) column.Children.Add(InsightTimers((id, head, hold, add) =>
                (timerId, timerHead, timerPause, timerMore) = (id, head, hold, add)));
            cards.Children.Clear();
            cards.Children.Add(column);
            if (pause || more || heading)
            {
                // Do not leave a repeating key on the same action of a different countdown.
                var target = before != timerId || heading ? timerHead : pause ? timerPause : timerMore;
                if (target?.Focus() != true) FocusBox();
            }
        }
        void Changed() => cards.Dispatcher.BeginInvoke(() => { if (cards.IsLoaded && showInsights) ShowTools(); });
        ShowTools();
        cards.Loaded += (_, _) => Timers.Changed += Changed;
        cards.Unloaded += (_, _) => Timers.Changed -= Changed;
        grid.Children.Add(cards);
        return grid;
    }

    private static SmoothBorder InsightPanel(FrameworkElement content, double inset = InsightInset)
    {
        var p = Theme.P;
        return new SmoothBorder
        {
            Child = content,
            Background = p.Card,
            BorderThickness = new Thickness(1),
            BorderBrush = p.CardLine,
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(inset - 1),
        };
    }

    private FrameworkElement InsightReadings(RowDefinition row)
    {
        var p = Theme.P;
        var contents = new DockPanel { LastChildFill = true };
        bool enabled = InsightsCountTokens;
        var top = new DockPanel { Height = 28, Margin = new Thickness(0, 0, 0, 8) };
        var graph = new Grid { MinHeight = 286, ClipToBounds = true };
        double drawnWidth = 0;
        TokenView? view = null;
        void Paint(bool force = false)
        {
            double width = Math.Floor(graph.ActualWidth);
            if (width <= 0 || graph.ActualHeight <= 0) return;
            double fixedHeight = contents.DesiredSize.Height - graph.DesiredSize.Height + 2 * InsightInset;
            row.MaxHeight = fixedHeight + Math.Max(graph.MinHeight, TokenSheet.BarsFrom + TokenSheet.PlotLimit(width));
            if (!force && drawnWidth == width) return;
            drawnWidth = width;
            graph.Children.Clear();
            if (width < TokenSheet.Least) return;
            if (!enabled)
            {
                var words = Theme.T(Tr("내역을 보려면 홈에서 토큰 사용량을 켜세요.", "Turn on token usage in Home to see the breakdown."), 13, p.TextDim, ellipsis: false);
                words.TextWrapping = TextWrapping.Wrap;
                words.VerticalAlignment = VerticalAlignment.Center;
                words.HorizontalAlignment = HorizontalAlignment.Center;
                graph.Children.Add(words);
                return;
            }
            var current = view ??= TokenStats.Query(insightPeriod, 0);
            if (TokenViews.Nothing(current, TokenStats.NoLogs, TokenStats.Indexing is not null || TokenStats.Counted is null) is { } empty)
            {
                var text = Theme.T(empty, 13, p.TextDim);
                text.HorizontalAlignment = HorizontalAlignment.Center;
                text.VerticalAlignment = VerticalAlignment.Center;
                graph.Children.Add(text);
                return;
            }
            var on = new Placed(width, TokenSheet.BarsFrom);
            long month = (insightPeriod == TokenPeriod.Month ? current : TokenStats.Query(TokenPeriod.Month, 0)).Sum.Total;
            var days = TokenSheet.Summary(on, current, width, month, InsightsKeyName);
            days.Margin = new Thickness(0, TokenSheet.BarsFrom, 0, 0);
            graph.Children.Add(on);
            graph.Children.Add(days);
        }
        graph.SizeChanged += (_, _) => Paint();
        void Updated()
        {
            if (!graph.Dispatcher.CheckAccess())
            {
                graph.Dispatcher.BeginInvoke(Updated);
                return;
            }
            if (!graph.IsLoaded) return;
            view = null;
            Paint(true);
        }
        if (enabled)
        {
            var options = new[] { TokenPeriod.Month, TokenPeriod.Week, TokenPeriod.Day };
            var period = new Segmented(options.Select(period => (period.ToString(), TokenViews.Short(period))), insightPeriod.ToString());
            period.Picked += selected =>
            {
                insightPeriod = Enum.Parse<TokenPeriod>(selected);
                Updated();
            };
            period.TakeKeyboard();
            DockPanel.SetDock(period, Dock.Right);
            top.Children.Add(period);
            graph.Loaded += (_, _) =>
            {
                TokenStats.Updated += Updated;
                if (!Demo.On) TokenStats.Look();
            };
            graph.Unloaded += (_, _) => TokenStats.Updated -= Updated;
        }
        top.Children.Add(Theme.Label(Tr("AI 사용량", "AI Usage"), 15, p.Text, Theme.Semi, ellipsis: true));
        DockPanel.SetDock(top, Dock.Top);
        contents.Children.Add(top);
        var bottom = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
        var accounts = ActionButton.Make(Tr("AI 계정", "AI Accounts"), false, () => host.OpenSettings("accounts"));
        DockPanel.SetDock(accounts, Dock.Right);
        bottom.Children.Add(accounts);
        var note = Theme.Label("", 12, p.TextFaint, ellipsis: true);
        bottom.Children.Add(note);
        DockPanel.SetDock(bottom, Dock.Bottom);
        contents.Children.Add(bottom);
        var rail = new Grid();
        DockPanel.SetDock(rail, Dock.Bottom);
        contents.Children.Add(rail);
        void ShowAccounts()
        {
            var limits = InsightAccounts();
            note.Text = limits.Note;
            rail.Children.Clear();
            if (limits.Panel is { } panel) rail.Children.Add(panel);
        }
        void AccountsChanged() => rail.Dispatcher.BeginInvoke(() => { if (rail.IsLoaded) ShowAccounts(); });
        ShowAccounts();
        rail.Loaded += (_, _) => AiUsage.Updated += AccountsChanged;
        rail.Unloaded += (_, _) => AiUsage.Updated -= AccountsChanged;
        contents.Children.Add(graph);
        var card = InsightPanel(contents);
        card.MinHeight = 474;
        return card;
    }

    private static (FrameworkElement? Panel, string Note) InsightAccounts()
    {
        var p = Theme.P;
        var accounts = UsageParts.Readings();
        if (accounts.Length == 0) return (null, "");
        var row = new UniformGrid { Rows = 1, Columns = accounts.Length, Margin = new Thickness(-6, 0, -6, 0) };
        foreach (var account in accounts)
        {
            var page = account.Page!;
            var col = new StackPanel { Margin = new Thickness(6, 11, 6, 12), ToolTip = account.Tip };
            col.Children.Add(Theme.Label(account.Title, 12, p.TextDim, Theme.Medium, ellipsis: true));
            var line = Theme.Label(page.Main.Percent + "%  " + page.Counted, 12, p.Text, Theme.Medium, ellipsis: true);
            line.Margin = new Thickness(0, 3, 0, 8);
            col.Children.Add(line);
            col.Children.Add(GaugeBar.Compact(page.Main.Share, page.Main.Level));
            row.Children.Add(col);
        }
        var plate = new Border { BorderBrush = p.Line, BorderThickness = new Thickness(0, 1, 0, 1), Margin = new Thickness(0, 12, 0, 0), Child = row };
        return (plate, accounts[0].Page!.Main.Resets ?? "");
    }

    private UsageColumn InsightCommands(int count, bool timer)
    {
        var p = Theme.P;
        var stack = new StackPanel();
        var line = new DockPanel { Height = 28, Margin = new Thickness(2, 0, 0, 3) };
        var choose = Section2.Adder(Tr("고르기", "Choose"), Tr("명령 고르기", "Choose Commands"), () =>
        {
            SetInsights(false);
            ChooseHomeCommands();
        }, G.Pen);
        choose.VerticalAlignment = VerticalAlignment.Center;
        if (choose is InvokeBorder hit) hit.TakeKeyboard();
        DockPanel.SetDock(choose, Dock.Right);
        line.Children.Add(choose);
        var list = Theme.Glyph('\uE8FD', 12, p.TextDim);
        list.Margin = new Thickness(2, 0, 8, 0);
        list.VerticalAlignment = VerticalAlignment.Center;
        line.Children.Add(list);
        line.Children.Add(Theme.Label(Home.Name(Home.CommandsKey), 13, p.Text, Theme.Semi, ellipsis: true));
        stack.Children.Add(line);
        FrameworkElement Command(SysEntry c)
        {
            var row = WorkspaceButton(c.Glyph, c.Title, () => host.RunCommand(c.Id), caption: true, command: true);
            row.Height = UsageColumn.RowHeight;
            row.ToolTip = c.Subtitle;
            var glyph = Theme.Glyph(G.Right, 10, p.TextFaint);
            glyph.IsHitTestVisible = false;
            glyph.VerticalAlignment = VerticalAlignment.Center;
            glyph.HorizontalAlignment = HorizontalAlignment.Right;
            glyph.Margin = new Thickness(0, 0, 8, 0);
            row.Padding = new Thickness(2, 0, 25, 0);
            return new Grid { Children = { row, glyph } };
        }
        var rows = new StackPanel();
        stack.Children.Add(rows);
        var column = new UsageColumn(rows, count, Command);
        var card = InsightPanel(stack, 10);
        if (timer) card.Margin = new Thickness(0, 0, 0, InsightGap);
        DockPanel.SetDock(card, Dock.Top);
        column.Children.Add(card);
        return column;
    }

    private FrameworkElement InsightTimers(Action<string?, InvokeBorder, InvokeBorder?, InvokeBorder?> buttons)
    {
        var p = Theme.P;
        var stack = new StackPanel();
        var head = WorkspaceButton(G.Stopwatch, Home.Name("timers"), () => Go(Mode.Timers), caption: true, title: true);
        stack.Children.Add(head);
        var waiting = Timers.WithPaused.ToList();
        var timer = Timers.Featured(waiting);
        if (timer is null) buttons(null, head, null, null);
        if (timer is not null)
        {
            var row = new DockPanel { Height = 40, Margin = new Thickness(5, 0, 0, 0) };
            var extend = WorkspaceButton(G.Add, Tr("5분 더", "Add 5 minutes"), () => Timers.Extend(timer.Id, TimeSpan.FromMinutes(5)));
            var pause = WorkspaceButton(timer.PausedLeft is null ? '\uE769' : '\uE768',
                timer.PausedLeft is null ? Tr("일시 정지", "Pause") : Tr("계속", "Resume"),
                () => Timers.SetPaused(timer.Id, timer.PausedLeft is null));
            DockPanel.SetDock(extend, Dock.Right);
            buttons(timer.Id, head, pause, extend);
            DockPanel.SetDock(pause, Dock.Right);
            row.Children.Add(extend);
            row.Children.Add(pause);
            var clock = Theme.Label(Timers.LeftText(timer.Left), 20, p.Text, Theme.Medium);
            clock.Margin = new Thickness(0, 0, 9, 0);
            row.Children.Add(clock);
            row.Children.Add(Theme.Label(timer.Label, 13, p.TextDim, ellipsis: true));
            stack.Children.Add(row);
            var track = GaugeBar.Compact();
            track.Margin = new Thickness(5, 2, 5, 6);
            void ReadTime()
            {
                clock.Text = Timers.LeftText(timer.Left);
                track.Share = timer.Left.TotalMilliseconds / Math.Max(1, timer.Due - (double)timer.Started);
            }
            ReadTime();
            // Reuse the launcher's live clock while it is visible. Paused timers need no ticks.
            if (timer.PausedLeft is null) insightClock = ReadTime;
            stack.Children.Add(track);
        }
        foreach (var reminder in waiting.Where(t => t.Kind == "reminder").Take(3))
        {
            var row = new DockPanel { Height = 29, Margin = new Thickness(5, 0, 5, 0) };
            var when = Theme.Label(Timers.WhenText(reminder.DueAt), 12, p.TextFaint, ellipsis: true);
            when.MaxWidth = 112;
            DockPanel.SetDock(when, Dock.Right);
            row.Children.Add(when);
            var bell = Theme.Glyph(G.Bell, 12, p.TextDim);
            bell.Margin = new Thickness(0, 0, 9, 0);
            bell.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(bell);
            row.Children.Add(Theme.Label(reminder.Label, 13, p.Text, ellipsis: true));
            stack.Children.Add(row);
        }
        if (waiting.Count == 0) stack.Children.Add(WorkspaceButton(G.Add, Tr("타이머 추가", "Add timer"), () => Go(Mode.Timers), caption: true));
        return InsightPanel(stack, 10);
    }
}
