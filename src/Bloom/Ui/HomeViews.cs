using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Ai;
using Bloom.Search;

namespace Bloom.Ui;

/// The home's own blocks (not result rows): the AI usage cards and the week strip.
internal static class HomeViews
{
    /// One card per account (Claude, ChatGPT; up to four in a row, more rows below — the user found two by two untidy):
    /// each limit as a thin bar, its percent and how long until it resets. A card names its account in the user's own
    /// words, or by e-mail when one kind has two (AiUsage.Who). `edit` (홈 편집): ‹ › swap a card with its neighbour in
    /// 설정's account order, then Moved draws the home again; ✎ asks Rename for the account's words.
    public static FrameworkElement Usage(List<UsageAccount> accounts, (Action Moved, Action<string> Rename)? edit = null, Action? openAccounts = null)
    {
        if (accounts.Count == 0)
        {
            var none = Theme.T(AiUsage.Busy ? Tr("AI 사용량 조회 중…", "Checking AI usage…") : Tr("사용량 조회 실패 · Claude Code · Codex · Antigravity CLI 로그인 상태를 확인하고 ↻로 다시 조회하세요", "Failed to fetch usage · Check your Claude Code, Codex, or Antigravity CLI sign-in and click ↻ to retry"), 12.5, Theme.P.TextFaint);
            none.Margin = new Thickness(22, 2, 22, 8);
            return none;
        }
        var grid = new Grid { Margin = new Thickness(16, 0, 16, 6) };
        // the cards' heads are as tall as the tallest (Shared): one card's line under its name no longer moves its bars
        // below the others'
        Grid.SetIsSharedSizeScope(grid, true);
        int columns = Math.Min(accounts.Count, PerRow);
        for (int c = 0; c < columns; c++) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        // 홈 편집's tools move and rename accounts: an API key's balance card and another PC's account (T3OtherPc) are none,
        // and stay where they are
        var movable = accounts.Where(Movable).ToList();
        // when some cards say whose account they are, every card that can says it too: no head is left with an empty line
        bool lines = accounts.Any(a => Core.AiAccounts.Find(a.Id)?.Alias is not { Length: > 0 } && AiUsage.Who(a, accounts) is not null);
        for (int i = 0; i < accounts.Count; i++)
        {
            if (i % PerRow == 0) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var a = accounts[i];
            var card = Card(a, AiUsage.Who(a, accounts) ?? (lines ? AiUsage.Line(a) : null), edit is { } e && Movable(a) ? CardTools(movable, movable.IndexOf(a), e) : null, openAccounts);
            card.Margin = new Thickness(4, i >= PerRow ? 8 : 0, 4, 0);
            Grid.SetColumn(card, i % PerRow);
            Grid.SetRow(card, i / PerRow);
            grid.Children.Add(card);
        }
        return grid;
    }

    private const int PerRow = 4;

    private static bool Movable(UsageAccount a) => a.Balance is null && !a.OtherPc;

    /// A card narrower than this (three in a 360 px home column are about 100) keeps less room at its sides, so its
    /// name and a limit's "5시간" stay whole beside the numbers.
    private const double NarrowCard = 120;

    private static Thickness CardPadding(double width)
    {
        double side = width < NarrowCard ? 10 : 14;
        return new Thickness(side, 12, side, 12);
    }

    private static readonly Dictionary<string, int> CardPages = new();

    /// Groups an account's limits into card pages only when a secondary model group has multiple limits (or more than
    /// three limits total), keeping single-line secondary limits like Claude's model week on one 3-line card.
    internal static List<(string? Group, List<UsageLimit> Limits)> LimitPages(List<UsageLimit> limits)
    {
        var primary = limits.Where(l => l.Model is null).ToList();
        var groups = new List<(string Model, List<UsageLimit> Limits)>();
        var byModel = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var l in limits)
        {
            if (l.Model is not { Length: > 0 } model) continue;
            if (!byModel.TryGetValue(model, out int idx))
            {
                idx = groups.Count;
                byModel[model] = idx;
                groups.Add((model, new List<UsageLimit>()));
            }
            groups[idx].Limits.Add(l);
        }
        if (groups.Count == 0 || (groups.All(g => g.Limits.Count < 2) && limits.Count <= 3))
            return [(null, limits.Take(3).ToList())];

        var pages = new List<(string? Group, List<UsageLimit> Limits)>(1 + groups.Count);
        if (primary.Count > 0) pages.Add((null, primary.Take(2).ToList()));
        foreach (var (model, list) in groups) pages.Add((model, list.Take(2).ToList()));
        return pages;
    }

    private static string PageRowLabel(UsageLimit l, string? group) =>
        group is null ? l.Title
        : l.WindowMins == UsageLimit.SessionMins ? Tr("5시간", "5-hour")
        : l.WindowMins == UsageLimit.WeekMins ? Tr("주간", "Weekly")
        : l.Title;

    private static (SmoothBorder Pill, TextBlock Label) PagerPill(int page, int total)
    {
        var label = Theme.Label($"{page + 1}/{total}", 10.5, Theme.P.TextDim, Theme.Medium, inBorder: true);
        Typography.SetNumeralAlignment(label, FontNumeralAlignment.Tabular);
        var pill = new SmoothBorder
        {
            Height = 16,
            CornerRadius = Radii.Control(4, 16),
            Background = Theme.P.Tile,
            Padding = new Thickness(5, 0, 5, 0),
            Margin = new Thickness(6, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = Cursors.Hand,
            ToolTip = Tr("클릭하여 그룹 전환", "Click to switch model group"),
            Child = label,
        };
        pill.MouseEnter += (_, _) =>
        {
            pill.Background = Theme.P.Hover;
            label.Foreground = Theme.P.Text;
        };
        pill.MouseLeave += (_, _) =>
        {
            pill.Background = Theme.P.Tile;
            label.Foreground = Theme.P.TextDim;
        };
        return (pill, label);
    }

    /// `content` in a one-row grid whose height is shared (`group`) with the same part of the other cards in the
    /// usage block (its grid is the size scope).
    private static Grid Shared(UIElement content, string group)
    {
        var g = new Grid();
        g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto, SharedSizeGroup = group });
        g.Children.Add(content);
        return g;
    }

    private static void AddLimitRow(StackPanel rows, UsageLimit l, string? group, bool left)
    {
        bool hot = l.Percent >= 90;
        var row = new Grid { Margin = new Thickness(0, 2, 0, 0) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.Children.Add(Theme.T(PageRowLabel(l, group), 11, Theme.P.TextDim));
        var right = new TextBlock { HorizontalAlignment = HorizontalAlignment.Right };
        if (hot) // a mark as well as the colour: red alone is not a warning for everyone
            right.Inlines.Add(new System.Windows.Documents.Run(G.Warning.ToString() + " ") { FontFamily = Theme.IconFont, FontSize = 10.5, Foreground = Theme.P.Danger });
        right.Inlines.Add(new System.Windows.Documents.Run($"{Shown(l.Percent, left)}%") { FontFamily = Theme.Sans, FontSize = 11.5, FontWeight = hot ? Theme.Semi : Theme.Medium, Foreground = hot ? Theme.P.Danger : Theme.P.Text });
        if (left)
            right.Inlines.Add(new System.Windows.Documents.Run(Tr(" 남음", " left")) { FontFamily = Theme.Sans, FontSize = 11, Foreground = Theme.P.TextDim });
        if (l.Resets is { } r)
            right.Inlines.Add(new System.Windows.Documents.Run("  " + Ago(r - DateTime.Now)) { FontFamily = Theme.Sans, FontSize = 11, Foreground = Theme.P.TextFaint });
        Typography.SetNumeralAlignment(right, FontNumeralAlignment.Tabular);
        Grid.SetColumn(right, 1);
        row.Children.Add(right);
        rows.Children.Add(row);
        rows.Children.Add(Bar(left ? Shown(l.Percent, true) : l.Percent, hot));
    }

    /// 홈 편집's ‹ › ✎ for a card (as a block has ▲ ▼ ✕).
    private static SmoothBorder CardTools(List<UsageAccount> accounts, int i, (Action Moved, Action<string> Rename) edit)
    {
        string id = accounts[i].Id;
        void Swap(int with)
        {
            Core.AiAccounts.Swap(id, accounts[with].Id);
            UsageExport.Changed();
            edit.Moved();
        }
        return EditBar(
            (G.Left, Tr("앞으로", "Move earlier"), i > 0, () => Swap(i - 1)),
            (G.Right, Tr("뒤로", "Move later"), i < accounts.Count - 1, () => Swap(i + 1)),
            (G.Pen, Tr("표시 이름 바꾸기", "Change display name"), true, () => edit.Rename(id)));
    }

    /// 홈 편집's small bar of glyph buttons (a block's ▲ ▼ ✕, a usage card's ‹ › ✎), at the right of where it is put.
    public static SmoothBorder EditBar(params (char glyph, string tip, bool enabled, Action run)[] tools) =>
        Pill(tools.Select(t => (UIElement)EditButton(t.glyph, t.tip, t.enabled, t.run)).ToArray());

    /// One of 홈 편집's glyph buttons; `run` null: no click of its own (a handle wired by the caller).
    public static SmoothBorder EditButton(char glyph, string tip, bool enabled, Action? run)
    {
        var g = Theme.Glyph(glyph, 10.5, enabled ? Theme.P.TextDim : Theme.P.Track);
        g.HorizontalAlignment = HorizontalAlignment.Center;
        g.VerticalAlignment = VerticalAlignment.Center;
        var b = new SmoothBorder { Width = 26, Height = 22, CornerRadius = Radii.Control(5, 22), Background = Brushes.Transparent, Child = g, ToolTip = tip, Cursor = enabled ? Cursors.Hand : Cursors.Arrow };
        if (!enabled) return b;
        b.MouseEnter += (_, _) => b.Background = Theme.P.Hover;
        b.MouseLeave += (_, _) => b.Background = Brushes.Transparent;
        if (run is not null)
            b.MouseLeftButtonUp += (_, e) =>
            {
                run();
                e.Handled = true;
            };
        return b;
    }

    /// 홈 편집's − n + on a list block: how many rows it shows (`min`…`max`). `words` (its tip, − and +) for another count
    /// (컬러 팔레트's colours).
    public static SmoothBorder Stepper(int value, int min, int max, Action<int> set, (string tip, string fewer, string more)? words = null)
    {
        var (tip, fewer, more) = words ?? (Tr($"표시 개수 ({min}–{max})", $"Item count ({min}–{max})"), Tr("개수 줄이기", "Show fewer"), Tr("개수 늘리기", "Show more"));
        var n = Theme.T(value.ToString(System.Globalization.CultureInfo.InvariantCulture), 11.5, Theme.P.Text, Theme.Medium, false);
        n.MinWidth = 16;
        n.TextAlignment = TextAlignment.Center;
        n.VerticalAlignment = VerticalAlignment.Center;
        n.ToolTip = tip;
        return Pill(EditButton(G.Minus, fewer, value > min, () => set(value - 1)), n, EditButton(G.Add, more, value < max, () => set(value + 1)));
    }

    /// 홈 편집's columns picker at the home's top: "열" and 1 · 2 · 3 in the edit tools' pill, `picked` lit (0: the count
    /// shown, before a pick), `pick` told a count pressed. `shown` fewer than picked (a launcher too narrow, or a monitor
    /// too small to widen it to): a faint line says how many show.
    public static FrameworkElement ColumnPicker(int picked, int shown, int most, Action<int> pick)
    {
        int lit = picked > 0 ? picked : shown;
        var keys = new List<UIElement>();
        for (int n = 1; n <= most; n++)
        {
            int count = n;
            bool on = n == lit;
            var digit = Theme.T(n.ToString(System.Globalization.CultureInfo.InvariantCulture), 11.5, on ? Theme.P.AccentText : Theme.P.TextDim, on ? Theme.Semi : Theme.Medium, false);
            digit.HorizontalAlignment = HorizontalAlignment.Center;
            digit.VerticalAlignment = VerticalAlignment.Center;
            var b = new SmoothBorder { Width = 26, Height = 22, CornerRadius = Radii.Control(5, 22), Background = on ? Theme.P.AccentSoft : Brushes.Transparent, Child = digit, Cursor = Cursors.Hand, ToolTip = n == 1 ? Tr("1열", "1 column") : Tr($"{n}열", $"{n} columns") };
            if (!on)
            {
                b.MouseEnter += (_, _) => b.Background = Theme.P.Hover;
                b.MouseLeave += (_, _) => b.Background = Brushes.Transparent;
            }
            b.MouseLeftButtonUp += (_, e) =>
            {
                pick(count);
                e.Handled = true;
            };
            keys.Add(b);
        }
        var row = new DockPanel { Margin = new Thickness(22, 8, 16, 4), LastChildFill = false };
        var label = Theme.T(Tr("열", "Columns"), 12, Theme.P.TextFaint, Theme.Regular, false);
        label.VerticalAlignment = VerticalAlignment.Center;
        label.Margin = new Thickness(0, 0, 10, 0);
        row.Children.Add(label);
        var pill = Pill(keys.ToArray());
        pill.HorizontalAlignment = HorizontalAlignment.Left;
        pill.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(pill);
        if (picked > shown)
        {
            var note = Theme.T(Tr($"창이 좁아 {shown}열로 표시", $"Window too narrow, showing {shown}"), 12, Theme.P.TextFaint, Theme.Regular, false);
            note.VerticalAlignment = VerticalAlignment.Center;
            note.Margin = new Thickness(10, 0, 0, 0);
            row.Children.Add(note);
        }
        return row;
    }

    /// A dashed rounded outline over the whole of what it is put in (홈 편집's "+ 블록 추가"), with the corners every
    /// SmoothBorder has.
    public static FrameworkElement Dashes(Brush line) => new DashedOutline(line) { IsHitTestVisible = false };

    private sealed class DashedOutline(Brush line) : FrameworkElement
    {
        private static readonly DashStyle Dash = MakeDash();

        private static DashStyle MakeDash()
        {
            var d = new DashStyle(new double[] { 4, 3 }, 0);
            d.Freeze();
            return d;
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (ActualWidth <= 1 || ActualHeight <= 1) return;
            // the stroke inside the box, as a 1 px Border line is
            dc.DrawGeometry(null, new Pen(line, 1) { DashStyle = Dash }, SmoothBorder.Shape(new Rect(0.5, 0.5, ActualWidth - 1, ActualHeight - 1), Radii.Card(10), 0.5));
        }
    }

    /// "+ 블록 추가" with nothing hidden: says so, takes no clicks (no row: the keys pass it by).
    public static FrameworkElement NoneHidden()
    {
        var g = new Grid { Height = 44, Margin = new Thickness(16, 8, 16, 4) };
        g.Children.Add(Dashes(Theme.P.Line));
        var t = Theme.T(Tr("숨긴 블록 없음 · 블록의 ✕로 숨기면 여기서 다시 추가할 수 있습니다", "No hidden blocks · Blocks hidden via ✕ can be re-added here"), 12, Theme.P.TextFaint);
        t.Margin = new Thickness(16, 0, 16, 1);
        g.Children.Add(t);
        return g;
    }

    /// 홈 편집's bar: its buttons in a row on a small popup-coloured plate.
    public static SmoothBorder Pill(params UIElement[] children)
    {
        var bar = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var c in children) bar.Children.Add(c);
        return new SmoothBorder
        {
            Child = bar,
            Background = Theme.P.Popup,
            BorderBrush = Theme.P.PopupLine,
            BorderThickness = new Thickness(1),
            CornerRadius = Radii.Control(7),
            Padding = new Thickness(2),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
        };
    }

    /// `who`: the line under the name that says whose account it is (AiUsage.Who; with the user's own words for the
    /// account the card is named by them and has no such line). `tools` (홈 편집): a row of their own at the card's foot,
    /// over none of its words (on top they hid the plan; the cards were too narrow). `openAccounts`: 설정 > AI 계정.
    private static Border Card(UsageAccount a, string? who, FrameworkElement? tools = null, Action? openAccounts = null)
    {
        var account = Core.AiAccounts.Find(a.Id);
        string? alias = account?.Alias is { Length: > 0 } words ? words : null;
        bool failed = account is not null && AiUsage.Failed(a.Id);
        var pages = failed ? new List<(string? Group, List<UsageLimit> Limits)>() : LimitPages(a.Limits);
        int page = pages.Count > 1 && CardPages.TryGetValue(a.Id, out int saved) && saved >= 0 && saved < pages.Count ? saved : 0;

        var stack = new StackPanel();
        // [mark][name] … [plan badge][pager][age] on one line, the name ending in … when it doesn't fit (CardHead)
        // another PC's account: its kind's company logo (it has no AiAccount, so no logo of the user's)
        string? logo = account is not null ? Ai.UsageIcons.Shown(account) : a.OtherPc && a.Kind is { } kind ? Ai.OfficialLogos.For(kind) : null;
        var mark = UsageLogo.Mark(logo, UsageLogo.Letter(a.Name, account?.Kind ?? a.Kind), 16);
        mark.Margin = new Thickness(0, 0, 6, 0);
        var name = Theme.T(alias ?? a.Name, 12.5, Theme.P.Text, Theme.Semi);
        SmoothBorder? badge = null;
        if (a.Plan is { Length: > 0 } plan) // not known = no badge
            badge = new SmoothBorder { Height = 16, CornerRadius = Radii.Control(4, 16), Background = Theme.P.Tile, Padding = new Thickness(5, 0, 5, 0), Margin = new Thickness(6, 0, 0, 0), Child = Theme.Label(plan, 11, Theme.P.TextDim, Theme.Medium, inBorder: true) };
        SmoothBorder? pager = null;
        TextBlock? pagerText = null;
        if (pages.Count > 1) (pager, pagerText) = PagerPill(page, pages.Count);
        TextBlock? age = null;
        bool stale = DateTime.Now - a.Fetched > TimeSpan.FromMinutes(15); // this side failed since: its numbers are old
        if (Ai.T3OtherPc.NeedsRefresh(a, DateTime.Now)) // another PC's T3 sent nothing for a day: say so, not how long
        {
            age = Theme.T(Tr("갱신 필요", "Needs refresh"), 11, Theme.P.TextFaint, Theme.Regular, false);
            string at = a.Fetched.ToString("g", System.Globalization.CultureInfo.CurrentCulture);
            age.ToolTip = Tr($"{at}에 받았습니다. 양쪽 PC에서 T3가 켜져 있으면 업데이트됩니다.", $"Received {at}. Updates while T3 runs on both PCs");
            age.Margin = new Thickness(6, 0, 0, 0);
        }
        else if (stale)
        {
            age = Theme.T(Tr($"{Ago(DateTime.Now - a.Fetched)} 전", $"{Ago(DateTime.Now - a.Fetched)} ago"), 11, Theme.P.TextFaint, Theme.Regular, false);
            age.ToolTip = Tr("마지막으로 받은 때", "Last updated");
            age.Margin = new Thickness(6, 0, 0, 0);
        }
        var head = new StackPanel();
        head.Children.Add(new CardHead(mark, name, badge, pager, age) { Margin = new Thickness(0, 0, 0, 5) });
        if (alias is null && who is { Length: > 0 })
        {
            var mail = Theme.T(who, 11, Theme.P.TextFaint, Theme.Regular, false);
            mail.TextTrimming = TextTrimming.CharacterEllipsis;
            mail.Margin = new Thickness(0, -3, 0, 4);
            head.Children.Add(mail);
        }
        stack.Children.Add(Shared(head, "UsageHead"));
        bool left = Core.Settings.Current.UsageLeft;
        if (failed) // signed out: no old bars, the way back instead
        {
            var need = Theme.T(Tr("로그인이 풀려 사용량을 받지 못했습니다", "Signed out — could not fetch usage"), 11, Theme.P.TextDim, Theme.Regular, false);
            need.TextWrapping = TextWrapping.Wrap;
            need.Margin = new Thickness(0, 0, 0, 8);
            stack.Children.Add(need);
            stack.Children.Add(SignInAgain(account!, openAccounts));
        }
        var rows = new StackPanel { Opacity = stale ? 0.55 : 1 };
        void RenderPage()
        {
            if (pages.Count == 0) return;
            var (group, visible) = pages[page];
            name.Text = group ?? (alias ?? a.Name);
            if (pagerText is not null) pagerText.Text = $"{page + 1}/{pages.Count}";
            rows.Children.Clear();
            foreach (var l in visible) AddLimitRow(rows, l, group, left);
        }
        RenderPage();
        if (rows.Children.Count > 0) stack.Children.Add(rows);
        if (a.Balance is { } balance) // an API key's card: "잔액  $12.34"
        {
            var row = new Grid { Margin = new Thickness(0, 2, 0, 0) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(Theme.T(balance.Label, 11, Theme.P.TextDim));
            var amount = Theme.T(balance.Amount, 12.5, Theme.P.Text, Theme.Semi, false);
            Typography.SetNumeralAlignment(amount, FontNumeralAlignment.Tabular);
            Grid.SetColumn(amount, 1);
            row.Children.Add(amount);
            stack.Children.Add(row);
        }
        FrameworkElement body = stack;
        if (tools is not null)
        {
            var g = new Grid(); // the foot row lines up across a row of cards (they stretch to the tallest)
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.Children.Add(stack);
            tools.Margin = new Thickness(0, 6, -6, -4);
            Grid.SetRow(tools, 1);
            g.Children.Add(tools);
            body = g;
        }
        // a plain fill on the home, no outline (the home's cards and tiles are fills only)
        var card = new SmoothBorder
        {
            Background = Theme.P.Card,
            CornerRadius = Radii.Card(12),
            Padding = CardPadding(double.PositiveInfinity),
            Child = body,
            ToolTip = a.Balance?.Tip ?? string.Join("\n", a.Limits.Select(l => Tip(l, left))),
        };
        card.SizeChanged += (_, e) => card.Padding = CardPadding(e.NewSize.Width);
        if (pages.Count > 1)
        {
            void NextPage()
            {
                page = (page + 1) % pages.Count;
                CardPages[a.Id] = page;
                RenderPage();
            }
            if (pager is not null)
            {
                pager.MouseLeftButtonDown += (_, e) => e.Handled = true;
                pager.MouseLeftButtonUp += (_, e) =>
                {
                    NextPage();
                    e.Handled = true;
                };
            }
            if (tools is null)
            {
                card.Cursor = Cursors.Hand;
                card.MouseLeftButtonUp += (_, e) =>
                {
                    NextPage();
                    e.Handled = true;
                };
            }
        }
        return card;
    }

    /// 다시 로그인 on a signed-out card: an added account runs its CLI sign-in here (as 설정 > AI 계정 does), a default
    /// one is signed in from Claude Code or Codex itself, so it opens 설정 > AI 계정.
    private static FrameworkElement SignInAgain(Core.AiAccount account, Action? openAccounts)
    {
        var button = ToolUi.TextButton(Tr("다시 로그인", "Sign In Again"), () => { });
        button.Height = 24;
        button.Margin = new Thickness(0, 0, 0, 2);
        button.MouseLeftButtonUp += async (_, _) =>
        {
            if (account.IsDefault || UsageLogin.Open(account)) // the default has no sign-in of Bloom's; an open terminal is the user's to finish
            {
                openAccounts?.Invoke();
                return;
            }
            var owner = Window.GetWindow(button);
            string? error = await UsageLogin.Run(account);
            if (error is not null) ConfirmWindow.Tell(owner, Core.AiAccounts.Label(account), error);
        };
        return button;
    }

    /// A limit's tooltip line: the percent and the reset.
    private static string Tip(UsageLimit l, bool left)
    {
        string line = $"{l.Title}: {Shown(l.Percent, left)}%" + (left ? Tr(" 남음", " left") : "");
        return l.Resets is { } r ? line + Tr($" · {r:M/d HH:mm} 초기화", $" · Resets {r:M/d HH:mm}") : line;
    }

    /// The whole percent a card shows: used, or what's left (the two always add up to 100).
    private static double Shown(double used, bool left) => left ? Math.Max(0, 100 - Math.Round(used)) : Math.Round(used);

    /// A thin bar filled to percent; danger = the limit is nearly used up (≥ 90% used), either way it counts.
    internal static FrameworkElement Bar(double percent, bool danger)
    {
        double p = Math.Clamp(percent / 100, 0, 1);
        var g = new Grid { Height = 4, Margin = new Thickness(0, 3, 0, 2) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(p, 0.0001), GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(1 - p, 0.0001), GridUnitType.Star) });
        g.Children.Add(new SmoothBorder { CornerRadius = Radii.Control(2), Background = Theme.P.Track });
        var fill = new SmoothBorder { CornerRadius = Radii.Control(2), Background = danger ? Theme.P.Danger : Theme.P.Accent, Visibility = p <= 0 ? Visibility.Collapsed : Visibility.Visible };
        Grid.SetColumnSpan(g.Children[0], 2);
        g.Children.Add(fill);
        return g;
    }

    private static string Ago(TimeSpan t)
    {
        if (t.TotalMinutes < 1) return Tr("곧", "Soon");
        if (t.TotalMinutes < 60) return Tr($"{(int)t.TotalMinutes}분", $"{(int)t.TotalMinutes} min");
        if (t.TotalHours < 24) return Tr($"{(int)t.TotalHours}시간", $"{(int)t.TotalHours} hr");
        return Tr($"{(int)t.TotalDays}일", $"{(int)t.TotalDays}d");
    }

    private static readonly string[] Weekdays = { Tr("일", "Sun"), Tr("월", "Mon"), Tr("화", "Tue"), Tr("수", "Wed"), Tr("목", "Thu"), Tr("금", "Fri"), Tr("토", "Sat") };

    /// Today and the next six days, each with up to two marks; a click opens the calendar on that day.
    public static FrameworkElement Week(IReadOnlyDictionary<DateTime, List<DayMark>> marks, Action<DateTime> open)
    {
        var grid = new Grid { Margin = new Thickness(16, 0, 16, 6) };
        var today = DateTime.Today;
        for (int i = 0; i < 7; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var day = today.AddDays(i);
            var stack = new StackPanel { Margin = new Thickness(7, 5, 6, 6) };
            var top = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 3) };
            top.Children.Add(Theme.T(Weekdays[(int)day.DayOfWeek], 11, day.DayOfWeek == DayOfWeek.Sunday ? Theme.P.AccentText : Theme.P.TextFaint, Theme.Medium, false));
            // today shows by its cell's fill (below), its date as the others
            var num = Theme.T(day.Day.ToString(), 12, Theme.P.Text, Theme.Semi, false);
            num.Margin = new Thickness(5, 0, 0, 0);
            top.Children.Add(num);
            stack.Children.Add(top);
            var list = marks.TryGetValue(day, out var m) ? m : null;
            int shown = Math.Min(2, list?.Count ?? 0);
            for (int k = 0; k < shown; k++)
            {
                var mk = list![k];
                stack.Children.Add(new SmoothBorder
                {
                    Background = mk.Deadline ? Theme.P.AccentSoft : Theme.P.Tile,
                    CornerRadius = Radii.Control(4),
                    Padding = new Thickness(4, 0, 3, 1),
                    Margin = new Thickness(0, 2, 0, 0),
                    Child = Theme.T(mk.Label, 10.5, mk.Deadline ? Theme.P.AccentText : Theme.P.TextDim, Theme.Medium),
                });
            }
            if (list is not null && list.Count > shown)
            {
                var more = Theme.T($"+{list.Count - shown}", 10.5, Theme.P.TextFaint, Theme.Medium, false);
                more.Margin = new Thickness(2, 2, 0, 0);
                stack.Children.Add(more);
            }
            if (shown == 0)
            {
                var free = Theme.T("—", 10.5, Theme.P.Track, Theme.Regular, false);
                free.Margin = new Thickness(2, 2, 0, 0);
                stack.Children.Add(free);
            }
            var cell = new SmoothBorder
            {
                Child = stack,
                CornerRadius = Radii.Row(8),
                Margin = new Thickness(2, 0, 2, 0),
                Background = i == 0 ? Theme.P.Card : Brushes.Transparent,
                Cursor = Cursors.Hand,
                ToolTip = list is { Count: > 0 } ? string.Join("\n", list.Select(x => (x.Deadline ? Tr($"마감 · {x.Label}", $"Due · {x.Label}") : Tr($"할 일 · {x.Label}", $"To-do · {x.Label}")))) : null,
            };
            var bg = cell.Background;
            cell.MouseEnter += (_, _) => cell.Background = Theme.P.Hover;
            cell.MouseLeave += (_, _) => cell.Background = bg;
            var d = day;
            cell.MouseLeftButtonUp += (_, e) =>
            {
                open(d);
                e.Handled = true;
            };
            Grid.SetColumn(cell, i);
            grid.Children.Add(cell);
        }
        return grid;
    }
}
