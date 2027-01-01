using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Ai;
using Bloom.Search;

namespace Bloom.Ui;

/// The home's AI accounts (UsageBlock) in words, and small tools of 홈 편집.
internal static class HomeViews
{
    /// What the block shows, in words (Section.WidgetKey).
    public static string UsageKey(List<UsageAccount> accounts) => accounts.Count == 0 ? $"none:{AiUsage.Busy}" : $"{UsageLook.Now}:" + string.Join('\u001e', Say(accounts).Select(s => s.Key));

    /// An account goes by the user's own words, or by its e-mail when one kind has two (AiUsage.Who).
    public static List<UsageSays> Say(List<UsageAccount> accounts)
    {
        var now = DateTime.Now;
        return accounts.ConvertAll(a => UsageSays.Of(a, AiUsage.Who(a, accounts), now));
    }

    /// 홈 편집's tools move and rename accounts: an API key's balance card and another PC's account (T3OtherPc) are none, and
    /// stay where they are.
    private static bool Movable(UsageAccount a) => a.Balance is null && !a.OtherPc;

    /// 홈 편집's ‹ › ✎ for an account's card; null for one they do not move.
    public static SmoothBorder? ToolsOf(UsageAccount a, List<UsageAccount> accounts, (Action Moved, Action<string> Rename) edit,
        (double Room, Action<List<ActionItem>> More)? fit = null)
    {
        var movable = accounts.Where(Movable).ToList();
        return Movable(a) ? CardTools(movable, movable.IndexOf(a), edit, fit) : null;
    }

    /// Its place alone as steps to choose from; none for one they do not move.
    public static List<ActionItem> MovesOf(UsageAccount a, List<UsageAccount> accounts, Action moved)
    {
        var movable = accounts.Where(Movable).ToList();
        return Movable(a) ? Steps(Moves(movable, movable.IndexOf(a), moved)) : [];
    }

    /// Whether the user can give the account a name of their own.
    public static bool Named(UsageAccount a) => Movable(a) && Core.AiAccounts.Find(a.Id) is not null;

    /// ‹ › ✎ for one account's card.
    private static SmoothBorder CardTools(List<UsageAccount> accounts, int i, (Action Moved, Action<string> Rename) edit,
        (double Room, Action<List<ActionItem>> More)? fit) => EditBar(fit, Tools(accounts, i, edit));

    private static (char glyph, string tip, bool enabled, Action run)[] Tools(List<UsageAccount> accounts, int i, (Action Moved, Action<string> Rename) edit) =>
        [.. Moves(accounts, i, edit.Moved), (G.Pen, Tr("표시 이름 바꾸기", "Change display name"), true, () => edit.Rename(accounts[i].Id))];

    private static (char glyph, string tip, bool enabled, Action run)[] Moves(List<UsageAccount> accounts, int i, Action moved)
    {
        string id = accounts[i].Id;
        void Step(int by)
        {
            // the neighbour of now: a card kept as it was drawn may have others beside it than it had then
            string[] was = [.. AiUsage.Accounts.Where(Movable).Select(a => a.Id)], now = [.. was];
            int from = Array.IndexOf(was, id), to = from + by;
            if (from < 0 || to < 0 || to >= was.Length) return;
            (now[from], now[to]) = (now[to], now[from]);
            Order(was, now);
            moved();
        }
        return
        [
            (G.Left, Tr("앞으로", "Move earlier"), i > 0, () => Step(-1)),
            (G.Right, Tr("뒤로", "Move later"), i < accounts.Count - 1, () => Step(1)),
        ];
    }

    /// The accounts that stood in the order `was` stand in the order `now`, as one step of the home.
    public static void Order(IReadOnlyList<string> was, IReadOnlyList<string> now)
    {
        void Put(IReadOnlyList<string> ids)
        {
            Core.AiAccounts.Order(ids);
            UsageExport.Changed();
        }
        Core.HomeHistory.Step("usage", () => Put(now), () => Put(was));
    }

    /// The user's own words `typed` for an account, as one step of the home; none: its e-mail again.
    public static void Rename(Core.AiAccount a, string typed)
    {
        string? was = a.Alias, now = typed.Length == 0 ? null : typed;
        if (now != was) Core.HomeHistory.Step("usage", () => AiUsage.Rename(a, now), () => AiUsage.Rename(a, was));
    }

    private static List<ActionItem> Steps(params (char glyph, string tip, bool enabled, Action run)[] tools) =>
        [.. tools.Where(t => t.enabled).Select(t => new ActionItem { Glyph = t.glyph, Title = t.tip, Run = t.run, StayOpen = true })];

    /// 홈 편집's small bar of glyph buttons, a usage card's ‹ › ✎: narrow, beside the name on a card with two more in its row.
    private static SmoothBorder EditBar((double Room, Action<List<ActionItem>> More)? fit, params (char glyph, string tip, bool enabled, Action run)[] tools)
    {
        var bar = Pill(tools.Select(t => (UIElement)EditButton(t.glyph, t.tip, t.enabled, t.run, 20)).ToArray());
        if (fit is not { } line || double.IsPositiveInfinity(line.Room)) return bar;
        bar.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        if (bar.DesiredSize.Width <= line.Room) return bar;
        return Pill(EditButton(G.Several, Tr("더보기", "More"), true, () => line.More(Steps(tools))));
    }

    /// A small glyph button of such a bar.
    private static SmoothBorder EditButton(char glyph, string tip, bool enabled, Action run, double width = 26)
    {
        var g = Theme.Glyph(glyph, 10.5, enabled ? Theme.P.TextDim : Theme.P.Track);
        g.HorizontalAlignment = HorizontalAlignment.Center;
        g.VerticalAlignment = VerticalAlignment.Center;
        var b = new SmoothBorder { Width = width, Height = 22, CornerRadius = Radii.Control(22), Background = Brushes.Transparent, Child = g, ToolTip = tip, Cursor = enabled ? Cursors.Hand : Cursors.Arrow };
        if (!enabled) return b;
        b.MouseEnter += (_, _) => b.Background = Theme.P.Hover;
        b.MouseLeave += (_, _) => b.Background = Brushes.Transparent;
        b.MouseLeftButtonUp += (_, e) =>
        {
            run();
            e.Handled = true;
        };
        return b;
    }

    /// − n +: a count from `min` to `max` (컬러 팔레트's colours). `words`: its tip, those of − and of +.
    public static SmoothBorder Stepper(int value, int min, int max, Action<int> set, (string tip, string fewer, string more) words)
    {
        var (tip, fewer, more) = words;
        var n = Theme.T(value.ToString(System.Globalization.CultureInfo.InvariantCulture), 11.5, Theme.P.Text, Theme.Medium, false);
        n.MinWidth = 16;
        n.TextAlignment = TextAlignment.Center;
        n.VerticalAlignment = VerticalAlignment.Center;
        n.ToolTip = tip;
        return Pill(EditButton(G.Minus, fewer, value > min, () => set(value - 1)), n, EditButton(G.Add, more, value < max, () => set(value + 1)));
    }

    /// A dashed rounded outline over the whole of what it is put in (a place to drop files on), with the corners every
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
            dc.DrawGeometry(null, new Pen(line, 1) { DashStyle = Dash }, SmoothBorder.Shape(new Rect(0.5, 0.5, ActualWidth - 1, ActualHeight - 1), Radii.Raised, 0.5));
        }
    }

    /// Small buttons in a row on a popup-coloured plate.
    private static SmoothBorder Pill(params UIElement[] children)
    {
        var bar = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var c in children) bar.Children.Add(c);
        return new SmoothBorder
        {
            Child = bar,
            Background = Theme.P.Popup,
            BorderBrush = Theme.P.PopupLine,
            BorderThickness = new Thickness(1),
            CornerRadius = Radii.Control(26),
            Padding = new Thickness(2),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
        };
    }
}
