using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Shapes;
using Bloom.Ai;
using Bloom.Core;

namespace Bloom.Ui;

/// The account at the foot of the list (AccountFoot): the account or provider the open chat runs on, its plan, a dot
/// while CLI sessions are open, and what is left of the limit its taskbar shows. A click (or Ctrl+Shift+M) lists every
/// account and provider (ChatSides); picking one makes it the side new chats use: an empty chat changes over, a chat
/// with messages stays on its own and a new one opens on the pick. Its last line counts the open sessions with 모두 종료.
/// A T3 thread runs on what T3 chose: the foot names it, with what T3's own instance has left.
internal sealed partial class ChatWindow
{
    private readonly ContentControl accountHost = new() { Focusable = false, HorizontalContentAlignment = HorizontalAlignment.Stretch };
    private readonly PickerMenu accounts = new(312);
    private AccountFoot? accountChip;
    private string? accountShown; // what the foot says now, to tell when it is to be made again
    private int accountOpening;

    private Dictionary<string, SideUsage> t3Usage = [];
    private DateTime t3UsageRead;
    private static readonly TimeSpan T3UsageAge = TimeSpan.FromMinutes(1);

    private FrameworkElement AccountArea()
    {
        accounts.Closed += () =>
        {
            accountOpening++;
            if (accountChip is not null) accountChip.Held = false;
        };
        return accountHost;
    }

    private void PaintAccount()
    {
        string name, tip;
        string? logo = null, kind = AiMark.KindOf(thread.Model);
        var badges = new List<string>();
        SideUsage? usage;
        if (IsT3Chat)
        {
            string? instance = AiModels.T3Parts(thread.Model)?.Instance;
            ReadT3Usage();
            usage = instance is null ? null : t3Usage.GetValueOrDefault(instance);
            name = instance is null ? "T3" : T3.Catalog?.Instance(instance)?.Name ?? instance;
            if (instance is not null) badges.Add("T3");
            tip = name + "\n" + T3.ModelLabel(thread.Model) + "\n" + Tr("T3가 정한 계정", "Account chosen in T3");
        }
        else
        {
            var side = ChatSides.Find(ChatSides.KeyOf(thread));
            usage = ChatSides.Usage(side?.AccountId);
            logo = side?.Logo;
            name = side?.Title ?? ChatSides.KindName(AiModels.Provider(thread.Model));
            tip = string.Join(" ", new[] { ChatSides.KindName(side?.Kind ?? AiModels.Provider(thread.Model)), usage?.Plan }.Where(x => x is { Length: > 0 }));
        }
        if (usage?.Plan is { Length: > 0 } plan) badges.Add(plan);
        int live = host.Chats.Threads.Count(host.Chats.IsLive);
        string shown = string.Join("\n", name, tip, logo, kind, string.Join(" ", badges), usage?.Words, usage?.Level, usage?.Other?.Title, usage?.Other?.Percent, usage?.Other?.Resets, usage?.Resets is { } at ? TimerWords.Away(at - DateTime.Now) : "", live, UiStyle.Key, Theme.P.Dark);
        detail.Account(name, kind, usage, IsT3Chat);
        if (shown == accountShown) return;
        accountShown = shown;
        accountChip = new AccountFoot(kind, logo, name, badges, usage, live, OpenAccounts) { ToolTip = tip + "\n" + Tr("계정 바꾸기 (Ctrl+Shift+M)", "Switch account (Ctrl+Shift+M)") };
        accountHost.Content = accountChip;
    }

    /// What T3's own instances have left, for a chat T3 runs: read once a minute at most, as such chats are looked at.
    private async void ReadT3Usage()
    {
        if (DateTime.UtcNow - t3UsageRead < T3UsageAge) return;
        t3UsageRead = DateTime.UtcNow;
        t3Usage = await PickerUsage.T3Sides();
        if (!Dispatcher.HasShutdownStarted) UsageRead();
    }

    /// Numbers came: the foot, the new page's cards, and the foot of the lab's 모두 보기.
    private void UsageRead()
    {
        PaintAccount();
        if (!IsT3Chat) detail.RefreshUsage(true);
        PaintNewPage();
        studio?.PaintUsage();
    }

    /// The account list over the foot (Ctrl+Shift+M); currently available T3 accounts come last.
    private async void OpenAccounts()
    {
        if (accountChip is not { } chip) return;
        picker.Close();
        menu.Close();
        int opening = ++accountOpening;
        var before = thread;
        bool present = T3.Present;
        var cached = present ? T3.Catalog : null;
        ShowAccounts(chip, cached is not null);
        if (!present) return;
        try
        {
            var current = await T3.AccountCatalog();
            // Never reopen a closed menu, or move a choice out from under a pointer or keyboard selection.
            if (current is null || ReferenceEquals(current, cached) || accountOpening != opening || !accounts.CanRefresh ||
                !ReferenceEquals(before, thread) || accountChip != chip || !chip.IsLoaded || !T3.Present) return;
            ShowAccounts(chip, true);
        }
        catch (OperationCanceledException) { } // closing the chat
    }

    private void ShowAccounts(AccountFoot chip, bool includeT3)
    {
        string now = IsT3Chat ? "" : ChatSides.KeyOf(thread);
        var items = new List<PickerItem>();
        foreach (var group in ChatSides.All().GroupBy(side => side.Kind is "omp" or "api" ? Tr("omp와 API 키", "omp and API keys") : ChatSides.KindName(side.Kind)))
        {
            if (group.Count() > 1) items.Add(PickerItem.Section(group.Key));
            foreach (var s in group)
            {
                string? pct = ChatSides.Usage(s.AccountId) is { } u ? $"{u.Shown:0}%" : null;
                items.Add(new PickerItem(s.Title, s.Sub,
                    Lead: () => PickerMenu.Mark(s.Logo, s.Kind == "omp" ? "omp" : s.Title),
                    Tail: pct is null ? null : () => PickerMenu.Number(pct),
                    Checked: s.Key == now, Dim: !s.Usable,
                    Run: () => PickSide(s)));
            }
        }
        if (includeT3) AddT3Sides(items);
        chip.Held = true;
        accounts.Open(items, chip, above: true, SessionsLine());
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
            host.Chats.Chosen(thread);
            Header();
        }
        else Open(host.Chats.New());
        ShowToast(Tr($"{side.Title} 사용 중", $"Using {side.Title}"));
    }

    /// Each account starts with a model in its own advertised list. Never infer accounts from chat history.
    private void AddT3Sides(List<PickerItem> items)
    {
        var sides = T3.Catalog?.Providers.Where(p => p.Selectable && p.Models.Count > 0).ToList();
        if (sides is null || sides.Count == 0) return;
        if (sides.Count > 1) items.Add(PickerItem.Section("T3"));
        string? now = IsT3Chat && AiModels.T3Parts(thread.Model) is { } p ? p.Instance : null;
        foreach (var side in sides)
        {
            var first = side.Models[0];
            string model = AiModels.T3(side.Instance, first.Id);
            items.Add(new PickerItem(side.Name, first.Name,
                Lead: () => PickerMenu.Mark(ProviderLogo(model), side.Name),
                Checked: side.Instance == now,
                Run: () => PickT3Side(side.Name, model)));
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
            var all = GhostButton(Tr("모두 종료", "End all"), () =>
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
