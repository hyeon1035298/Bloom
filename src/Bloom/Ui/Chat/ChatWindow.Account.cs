using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// The account chip at the foot of the list: the account or provider the open chat runs on (its logo, its name, its
/// plan), a dot while CLI sessions are open, and under it what is left of the limit its taskbar shows with when it
/// starts again. A click (or Ctrl+Shift+M) lists every account and provider (ChatSides); picking one makes it the side
/// new chats use — an empty chat changes over, a chat with messages stays on its own and a new one opens on the pick.
/// Its last line counts the open sessions with 모두 종료. A T3 thread runs on what T3 chose: the chip only names it.
internal sealed partial class ChatWindow
{
    private readonly ContentControl accountHost = new();
    private readonly PickerMenu accounts = new(312);
    private SmoothBorder? accountChip;

    private FrameworkElement AccountArea()
    {
        var sp = new StackPanel();
        sp.Children.Add(new SmoothBorder { Height = 1, Background = Theme.P.Line });
        sp.Children.Add(accountHost);
        accounts.Closed += () =>
        {
            if (accountChip is not null) accountChip.Background = Brushes.Transparent;
        };
        return sp;
    }

    private void PaintAccount()
    {
        var chip = new SmoothBorder { Padding = new Thickness(12, 10, 12, 12), Background = Brushes.Transparent, Cursor = Cursors.Hand };
        var col = new StackPanel();
        var top = new Grid();
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        string name, sub;
        FrameworkElement mark;
        (double Left, DateTime? Resets, string? Plan)? usage = null;
        if (thread.T3 is not null)
        {
            name = "T3 · " + AiModels.Name(thread.Model);
            sub = AiModels.T3Parts(thread.Model) is { } t3p && T3.Catalog?.Instance(t3p.Instance)?.Name is { Length: > 0 } t3name ? "T3 · " + t3name : Tr("T3가 정한 계정", "Account chosen in T3");
            mark = PickerMenu.Mark(AiModels.T3Parts(thread.Model) is { } p ? T3Logo(p.Model) : null, "T3");
        }
        else
        {
            string key = ChatSides.KeyOf(thread);
            var side = ChatSides.Find(key);
            name = side?.Title ?? ChatSides.KindName(AiModels.Provider(thread.Model));
            usage = ChatSides.Usage(side?.AccountId);
            sub = usage?.Plan is { Length: > 0 } plan ? ChatSides.KindName(side!.Kind) + " " + plan : ChatSides.KindName(side?.Kind ?? AiModels.Provider(thread.Model));
            mark = PickerMenu.Mark(side?.Logo, side?.Kind is "omp" ? "omp" : side?.Title ?? "?");
        }
        top.Children.Add(mark);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 8, 0) };
        words.Children.Add(Theme.T(name, 13, thread.T3 is null ? Theme.P.Text : Theme.P.TextDim, Theme.Regular));
        words.Children.Add(Theme.T(sub, 11, Theme.P.TextFaint));
        Grid.SetColumn(words, 1);
        top.Children.Add(words);
        int live = host.Chats.Threads.Count(host.Chats.IsLive);
        if (live > 0)
        {
            var dot = new Ellipse { Width = 7, Height = 7, Fill = Theme.P.Accent, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0), ToolTip = Tr($"열린 세션 {live}", $"{live} open sessions") };
            Grid.SetColumn(dot, 2);
            top.Children.Add(dot);
        }
        var swap = Theme.Glyph('', 12, Theme.P.TextFaint); // Segoe Fluent "Sort": two arrows, up and down
        swap.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(swap, 3);
        top.Children.Add(swap);
        col.Children.Add(top);
        if (usage is { } u)
        {
            bool showLeft = Settings.Current.UsageLeft;
            double shown = showLeft ? u.Left : 100 - u.Left;
            var track = new Grid { Height = 4, Margin = new Thickness(0, 10, 0, 0) };
            track.Children.Add(new SmoothBorder { CornerRadius = new CornerRadius(2), Background = Theme.P.Track });
            track.Children.Add(new SmoothBorder { CornerRadius = new CornerRadius(2), Background = u.Left <= 10 ? Theme.P.Danger : Theme.P.Accent, HorizontalAlignment = HorizontalAlignment.Left, Width = Math.Max(0, (SideWidth - 24) * shown / 100) });
            col.Children.Add(track);
            var legend = new Grid { Margin = new Thickness(0, 5, 0, 0) };
            legend.Children.Add(Theme.T(showLeft ? Tr($"{u.Left:0}% 남음", $"{u.Left:0}% left") : Tr($"{100 - u.Left:0}% 사용", $"{100 - u.Left:0}% used"), 11, Theme.P.TextFaint, Theme.Regular, false));
            if (u.Resets is { } r)
            {
                var when = Theme.T(ChatSides.ResetText(r), 11, Theme.P.TextFaint, Theme.Regular, false);
                when.HorizontalAlignment = HorizontalAlignment.Right;
                legend.Children.Add(when);
            }
            col.Children.Add(legend);
        }
        chip.Child = col;
        chip.ToolTip = Tr("계정 바꾸기 (Ctrl+Shift+M)", "Switch account (Ctrl+Shift+M)");
        chip.MouseEnter += (_, _) => chip.Background = Theme.P.Hover;
        chip.MouseLeave += (_, _) =>
        {
            if (!accounts.IsOpen) chip.Background = Brushes.Transparent;
        };
        chip.MouseLeftButtonUp += (_, e) =>
        {
            OpenAccounts();
            e.Handled = true;
        };
        accountChip = chip;
        accountHost.Content = chip;
    }

    /// The account list over the chip (Ctrl+Shift+M); with T3 there, T3's accounts last (read from T3 the first time).
    private async void OpenAccounts()
    {
        if (accountChip is null) return;
        picker.Close();
        menu.Close();
        if (T3.Present && T3.Catalog is null)
        {
            var before = thread;
            await T3.Capabilities();
            if (!ReferenceEquals(before, thread) || accounts.IsOpen) return;
        }
        string now = thread.T3 is null ? ChatSides.KeyOf(thread) : "";
        var items = new List<PickerItem>();
        string? section = null;
        foreach (var side in ChatSides.All())
        {
            string head = side.Kind is "omp" or "api" ? Tr("omp · API 키", "omp · API keys") : ChatSides.KindName(side.Kind);
            if (head != section) items.Add(PickerItem.Section(section = head));
            var u = ChatSides.Usage(side.AccountId);
            string? pct = u is { } x ? (Settings.Current.UsageLeft ? x.Left : 100 - x.Left).ToString("0") + "%" : null;
            var s = side;
            items.Add(new PickerItem(s.Title, s.Sub,
                Lead: () => PickerMenu.Mark(s.Logo, s.Kind == "omp" ? "omp" : s.Title),
                Tail: pct is null ? null : () => PickerMenu.Number(pct),
                Checked: s.Key == now, Dim: !s.Usable,
                Run: () => PickSide(s)));
        }
        if (T3.Present) AddT3Sides(items);
        accountChip.Background = Theme.P.Hover;
        accounts.Open(items, accountChip, above: true, SessionsLine());
    }

    /// A pick from the list: a signed-out account leads to where it signs in; any other becomes the side new chats use.
    private void PickSide(ChatSide side)
    {
        if (!side.Usable && side.AccountId is not null)
        {
            host.OpenSettings("accounts");
            return;
        }
        string model = ChatSides.Use(side.Key);
        bool empty = thread.T3 is null && thread.Messages.Count == 0;
        if (empty)
        {
            Chats.SetModel(thread, model);
            host.Chats.PreStart(thread);
            Header();
        }
        else Open(host.Chats.New());
        ShowToast(Tr($"{side.Title} 사용 중", $"Using {side.Title}"));
    }

    /// T3's accounts (its provider instances that are on, never Antigravity's), each with the model a new thread on it
    /// starts with: the first T3Chats.Models names for it (the project's, the one last picked, a recent thread's), else
    /// the first T3 lists for it. Without T3's catalog, the instances those models name.
    private List<(string Instance, string Name, string Model)> T3Sides()
    {
        var models = T3.Models();
        string? InstanceOf(string m) => AiModels.T3Parts(m) is { } p ? p.Instance : null;
        var instances = T3.Catalog is { } c ? c.Providers.Where(p => p.Enabled).Select(p => p.Instance) : models.Select(InstanceOf).OfType<string>().Distinct();
        var list = new List<(string, string, string)>();
        foreach (string i in instances)
        {
            if (T3Threads.AntigravityInstance(i)) continue;
            string? model = models.Find(m => InstanceOf(m) == i) ?? (T3.Catalog?.Instance(i)?.Models.FirstOrDefault() is { } first ? AiModels.T3(i, first.Id) : null);
            if (model is null) continue;
            list.Add((i, T3.Catalog?.Instance(i)?.Name is { Length: > 0 } name ? name : i, model));
        }
        return list;
    }

    private void AddT3Sides(List<PickerItem> items)
    {
        var sides = T3Sides();
        if (sides.Count == 0) return;
        items.Add(PickerItem.Section("T3"));
        string? now = thread.T3 is not null && AiModels.T3Parts(thread.Model) is { } p ? p.Instance : null;
        foreach (var (instance, name, model) in sides)
        {
            string logo = AiModels.T3Parts(model)?.Model ?? "";
            items.Add(new PickerItem(name, AiModels.Name(model),
                Lead: () => PickerMenu.Mark(T3Logo(logo), name),
                Checked: instance == now,
                Run: () => PickT3Side(name, model)));
        }
    }

    /// A T3 account picked: a new T3 thread on its model, in the project last used.
    private void PickT3Side(string name, string model)
    {
        var t = T3.Draft();
        T3.SetModel(t, model);
        Open(t);
        ShowToast(Tr($"{name} 사용 중", $"Using {name}"));
    }

    /// The list's last line: how many CLI sessions are open, and 모두 종료 (none: 열린 세션 없음).
    private FrameworkElement SessionsLine()
    {
        var live = host.Chats.Threads.Where(host.Chats.IsLive).ToList();
        var g = new Grid { Margin = new Thickness(16, 2, 10, 2), MinHeight = 32 };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        if (live.Count > 0) g.Children.Add(new Ellipse { Width = 7, Height = 7, Fill = Theme.P.Accent, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, 9, 0) });
        var t = Theme.T(live.Count > 0 ? Tr($"열린 세션 {live.Count}", $"{live.Count} open sessions") : Tr("열린 세션 없음", "No open sessions"), 12, Theme.P.TextDim, Theme.Regular);
        t.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(t, 1);
        g.Children.Add(t);
        if (live.Count > 0)
        {
            var all = GhostButton(null, Tr("모두 종료", "End all"), () =>
            {
                accounts.Close();
                foreach (var x in live) host.Chats.EndSession(x);
            });
            all.ToolTip = Tr("모든 대화의 메모리를 해제합니다. 대화 기록은 유지됩니다.", "Unloads memory for all active chats. Chat history is kept.");
            Grid.SetColumn(all, 2);
            g.Children.Add(all);
        }
        return g;
    }

    public void CaptureAccountsForQa(string file)
    {
        OpenAccounts();
        accounts.Capture(file);
        accounts.Close();
    }
}
