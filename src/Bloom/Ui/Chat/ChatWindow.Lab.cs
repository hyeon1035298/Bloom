using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Bloom.App;
using Bloom.Core;
using Bloom.Lab;
using Bloom.Search;

namespace Bloom.Ui;

/// The chat window's lab side (디자인 실험실, while Settings.LabOn): the [대화 | 실험실] switch over the list turns the
/// list to + 새 실험 and the sessions by kind (LabSideList), and the page to an experiment's screen (a LabView of
/// LabViews). 새 실험 shows the four kinds as cards over the picked kind's start panel; once started the page is the
/// experiment's 실험 채팅 (LabChatPanel, with the composer at its foot) on the left and the screen on the right, under a
/// bar with its name, its kind, its own tools and ⋯. In a window too narrow for both the chat folds away and the bar's
/// 채팅 opens it over the screen's left side. A session is made when 새 실험 shows (the view needs its folder for
/// inputs) and deleted again if it is left with nothing in it. A screen whose run goes on keeps running when another is
/// opened (its row keeps its dot) until it ends; closing the window while one runs only hides it (HideWhileLabWorks).
/// The window is the views' ILabHost.
internal sealed partial class ChatWindow : ILabHost
{
    private bool labSide, labSwept, labFresh;
    private LabKind labKind = LabKind.ImagePrompt;
    private LabView? labView;
    private List<LabSession> labSessions = new();
    private readonly Dictionary<string, LabView> labRunning = new();
    private readonly Grid labArea = new() { Visibility = Visibility.Collapsed };
    private readonly LabChatPanel labChat = new();
    private Segmented sideSwitch = null!;
    private FrameworkElement sideSwitchRow = null!, newExperimentKey = null!;
    private string? labRenaming;

    /// Whether the page shows the chat beside the screen (wide enough), and, when it doesn't, whether 채팅 opened it.
    private bool labSplit, labChatOpen;

    /// The narrowest the screen gets beside the chat; narrower, the chat folds away.
    private const double LabScreenLeast = 760;

    private const string ChatSideKey = "chat", LabSideKey = "lab";

    /// 새 실험: the kind cards' row at most this wide, this far under the bar at most (a share of the page's height in a
    /// low window), the start panel this far under the cards.
    private const double NewWidth = 1240, NewTopMost = 96, NewTopShare = 0.08, NewGap = 28;

    /// A kind card's least height (the wide steps) and the gap between cards.
    private const double KindCardHeight = 136, KindCardGap = 12;

    private FrameworkElement BuildSideSwitch()
    {
        sideSwitch = new Segmented(new[] { (ChatSideKey, Tr("대화", "Chats")), (LabSideKey, Tr("실험실", "Lab")) }, ChatSideKey);
        sideSwitch.Fill();
        sideSwitch.Picked += v => SetSide(v == LabSideKey);
        sideSwitchRow = new Border { Child = sideSwitch, Margin = new Thickness(10, 0, 10, 8), Visibility = Settings.Current.LabOn ? Visibility.Visible : Visibility.Collapsed };
        return sideSwitchRow;
    }

    /// + 새 실험 at the top of the lab side's list.
    private FrameworkElement BuildNewExperimentKey()
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var plus = Theme.Glyph(G.Add, 11, Theme.P.Text);
        plus.VerticalAlignment = VerticalAlignment.Center;
        plus.Margin = new Thickness(0, 1, 7, 0);
        sp.Children.Add(plus);
        sp.Children.Add(Theme.T(Tr("새 실험", "New experiment"), 12.5, Theme.P.Text, Theme.Regular, false));
        var b = new SmoothBorder
        {
            Height = 32,
            Role = () => Radii.Control(16, 32),
            Background = Theme.P.Key,
            Margin = new Thickness(10, 0, 10, 6),
            Cursor = Cursors.Hand,
            Child = sp,
            ToolTip = Tr("새 실험 (Ctrl+N)", "New experiment (Ctrl+N)"),
            Visibility = Visibility.Collapsed,
        };
        b.MouseEnter += (_, _) => b.Background = Theme.P.Hover;
        b.MouseLeave += (_, _) => b.Background = Theme.P.Key;
        b.MouseLeftButtonUp += (_, e) =>
        {
            NewExperiment();
            e.Handled = true;
        };
        newExperimentKey = b;
        return b;
    }

    /// The list and the page turn to the lab side or back to the conversations. The screen shown on the lab side stays
    /// while the conversations show, and comes back with the switch; `show` false: the caller shows the screen it wants.
    private void SetSide(bool lab, bool show = true)
    {
        if (lab && !Settings.Current.LabOn) lab = false;
        if (sideSwitch.Value != (lab ? LabSideKey : ChatSideKey)) sideSwitch.Set(lab ? LabSideKey : ChatSideKey);
        if (lab == labSide) return;
        if (selecting) EndSelect();
        labSide = lab;
        newExperimentKey.Visibility = lab ? Visibility.Visible : Visibility.Collapsed;
        findHint.Text = lab ? Tr("실험 찾기", "Search experiments") : Tr("대화와 스레드 찾기", "Search chats and threads");
        freshKey.ToolTip = lab ? Tr("새 실험 (Ctrl+N)", "New experiment (Ctrl+N)") : Tr("새 대화 (Ctrl+N)", "New chat (Ctrl+N)");
        ShowFind(false);
        chat.Visibility = composerCard.Visibility = lab ? Visibility.Collapsed : Visibility.Visible;
        labArea.Visibility = lab ? Visibility.Visible : Visibility.Collapsed;
        if (lab)
        {
            LoadLab();
            if (labView is not null) LayoutLab();
            else if (show) NewExperiment(labKind);
        }
        Header();
        BuildList();
        PaintRail();
        PaintLabComposer();
        if (!lab) input.Focus();
    }

    /// The launcher's 디자인 실험실 command: the lab side, as it was left.
    public void ShowLab() => SetSide(true);

    /// 새 실험 (its key, Ctrl+N, a kind card, Bloom Lens, a home block): a fresh session of the kind (the one picked last),
    /// its start panel under the kind cards; `files` go to it as a drop would (a Lens capture), `address` into Extract
    /// Taste's address box.
    public void NewExperiment(LabKind? kind = null, IReadOnlyList<string>? files = null, string? address = null)
    {
        if (!Settings.Current.LabOn) return;
        if (!labSide) SetSide(true, show: false);
        LeaveView();
        labKind = kind ?? labKind;
        labFresh = true;
        ShowView(LabViews.Create(LabStore.New(labKind), this));
        if (files is { Count: > 0 }) LabTake(files);
        if (address is not null && labView?.AcceptAddress(address) == false) ShowToast(Tr("이 화면에서는 쓸 수 없는 주소입니다.", "This address can't be used here."));
    }

    /// A home block's listed experiment: its screen as it was left.
    public void OpenExperiment(LabSession s)
    {
        if (!Settings.Current.LabOn) return;
        OpenSession(s);
    }

    /// A listed session (its row, the filter's Enter): its screen as it was left.
    private void OpenSession(LabSession s)
    {
        if (!labSide) SetSide(true, show: false);
        if (labView?.Session.Id == s.Id) return;
        LeaveView();
        labFresh = false;
        if (labRunning.Remove(s.Id, out var running)) ShowView(running);
        else ShowView(LabViews.Create(s, this));
    }

    private void ShowView(LabView view)
    {
        labView = view;
        labFiles.Clear();
        ShowLabFiles();
        LayoutLab();
        Header();
        BuildList();
        PaintLabComposer();
    }

    /// The screen shown goes: one still running is kept (its run goes on), any other is let go; a session left with
    /// nothing in it is deleted. A question asked from the composer is stopped.
    private void LeaveView()
    {
        if (labView is not { } v) return;
        labView = null;
        labCts?.Cancel();
        if (v.Parent is Panel holder) holder.Children.Remove(v);
        if (v.Busy) labRunning[v.Session.Id] = v;
        else v.Dispose();
        if (LabSideList.Untouched(v.Session)) LabStore.Delete(v.Session);
    }

    /// The window closes for good (nothing runs, or Bloom quits): every screen stops (their sessions are saved as
    /// stopped), an empty 새 실험 session goes.
    private void CloseLab()
    {
        LeaveView();
        foreach (var v in labRunning.Values) v.Dispose();
        labRunning.Clear();
    }

    /// An experiment runs (on screen or left running off it) or the composer's question to a result is being answered.
    private bool LabWorking => labCts is not null || labView?.Busy == true || labRunning.Values.Any(v => v.Busy);

    /// Ticks while the window is hidden by HideWhileLabWorks: it closes for good once nothing runs.
    private DispatcherTimer? labHiddenWatch;

    /// The window closing (✕, Alt+F4) while an experiment runs only hides it: the run goes on and saves its result, the
    /// window comes back as it was left (Reopen), and once nothing runs any more it closes for good. Quitting Bloom still
    /// stops the runs (CloseLab).
    private void HideWhileLabWorks(CancelEventArgs e)
    {
        if (host.Quitting || !LabWorking) return;
        e.Cancel = true;
        Hide();
        if (labHiddenWatch is null)
        {
            labHiddenWatch = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            labHiddenWatch.Tick += (_, _) =>
            {
                if (LabWorking) return;
                labHiddenWatch.Stop();
                Close();
            };
        }
        labHiddenWatch.Start();
    }

    /// Opened again (Host) while hidden by HideWhileLabWorks: it shows as it was left.
    public void Reopen()
    {
        if (labHiddenWatch is not { IsEnabled: true } watch) return;
        watch.Stop();
        Show();
    }

    /// The page as the screen is: before its start under 새 실험's kind cards, after it beside its 실험 채팅 (over its
    /// left side from the bar's 채팅 in a narrow window).
    private void LayoutLab()
    {
        labArea.Children.Clear();
        labArea.ColumnDefinitions.Clear();
        labArea.SizeChanged -= OnLabAreaSize;
        labArea.SizeChanged += OnLabAreaSize;
        var v = labView;
        if (v is not { Started: true })
        {
            labSplit = false;
            labChat.Show(null);
            PlaceLabFoot(false);
        }
        if (v is null) return;
        if (v.Parent is Panel was) was.Children.Remove(v);
        if (v.Started)
        {
            v.Margin = new Thickness();
            labChat.Show(LabChat.Of(v.Session));
            labSplit = LabFitsChat();
            labChat.Visibility = labSplit || labChatOpen ? Visibility.Visible : Visibility.Collapsed;
            if (labSplit)
            {
                labArea.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(LabChatPanel.ColumnWidth) });
                labArea.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                labChat.Width = double.NaN;
                labChat.Background = null;
                Grid.SetColumn(v, 1);
            }
            else
            {
                labChat.Width = LabChatPanel.ColumnWidth;
                labChat.Background = Theme.P.Popup; // over the screen
                Grid.SetColumn(v, 0);
            }
            labChat.HorizontalAlignment = labSplit ? HorizontalAlignment.Stretch : HorizontalAlignment.Left;
            labArea.Children.Add(v);
            labArea.Children.Add(labChat);
            PlaceLabFoot(labSplit || labChatOpen);
            return;
        }
        if (!labFresh)
        {
            v.Margin = new Thickness();
            labArea.Children.Add(v);
            return;
        }
        var page = new Grid { MaxWidth = NewWidth, Margin = new Thickness(32, NewTop(), 32, 0) };
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        page.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var cards = new UniformGrid { Rows = 1, Margin = new Thickness(-KindCardGap / 2, 0, -KindCardGap / 2, 0) };
        foreach (var kind in Enum.GetValues<LabKind>()) cards.Children.Add(KindCard(kind, kind == v.Session.Kind));
        page.Children.Add(cards);
        var inset = v.StartInset;
        v.Margin = new Thickness(-inset.Left, NewGap - inset.Top, -inset.Right, 0);
        Grid.SetRow(v, 1);
        Grid.SetColumn(v, 0);
        page.Children.Add(v);
        labArea.Children.Add(page);
    }

    private double NewTop() => Math.Min(NewTopMost, labArea.ActualHeight * NewTopShare);

    /// The page holds the chat beside a screen of at least LabScreenLeast (a page not laid out yet is taken as wide).
    private bool LabFitsChat() => labArea.ActualWidth <= 0 || labArea.ActualWidth - LabChatPanel.ColumnWidth >= LabScreenLeast;

    private void OnLabAreaSize(object sender, SizeChangedEventArgs e)
    {
        if (labArea.Children.Count == 1 && labArea.Children[0] is Grid { MaxWidth: NewWidth } page) page.Margin = new Thickness(32, NewTop(), 32, 0);
        if (labView is { Started: true } && LabFitsChat() != labSplit)
        {
            LayoutLab();
            if (labSide) Header(); // 채팅 shows on the bar only while the chat is folded away
        }
    }

    /// 채팅 on the bar (a narrow window): the chat opens over the screen's left side, or folds away again.
    private void ToggleLabChat()
    {
        labChatOpen = !labChatOpen;
        LayoutLab();
        if (labSide) Header();
        PaintLabComposer();
        if (labChatOpen) labInput.Focus();
    }

    /// The composer at the foot of the chat, or under the screen (the window's own row) while the chat is folded away.
    private void PlaceLabFoot(bool inChat)
    {
        labFootHome ??= labFoot.Parent as Panel;
        if (inChat == labFootInChat && labFoot.Parent is not null) return;
        if (labFoot.Parent is Panel holder) holder.Children.Remove(labFoot);
        else if (labChat.Foot == labFoot) labChat.Foot = null;
        if (inChat) labChat.Foot = labFoot;
        else labFootHome?.Children.Add(labFoot);
        ArrangeLabComposer(inChat);
    }

    /// The window's row the composer was made in.
    private Panel? labFootHome;

    /// A kind on 새 실험: its glyph, what it takes in, its name and what it does; the picked one ringed in the accent.
    private SmoothBorder KindCard(LabKind kind, bool on)
    {
        bool narrow = layout == ChatLayout.Narrow;
        var col = new StackPanel();
        var top = new Grid();
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var glyph = Theme.Glyph(LabKindText.Glyph(kind), 15, Theme.P.Text);
        glyph.HorizontalAlignment = HorizontalAlignment.Center;
        glyph.VerticalAlignment = VerticalAlignment.Center;
        top.Children.Add(new SmoothBorder { Width = 32, Height = 32, CornerRadius = Radii.Control(9), Background = Theme.P.Key, Child = glyph });
        var takes = Theme.T(LabKindText.Inputs(kind), 11, Theme.P.TextFaint, Theme.Regular);
        takes.HorizontalAlignment = HorizontalAlignment.Right;
        takes.VerticalAlignment = VerticalAlignment.Center;
        takes.Margin = new Thickness(8, 0, 0, 0);
        Grid.SetColumn(takes, 1);
        top.Children.Add(takes);
        col.Children.Add(top);
        var name = Theme.T(LabKindText.Name(kind), 14, Theme.P.Text, Theme.Semi);
        name.Margin = new Thickness(0, narrow ? 10 : 12, 0, 4);
        col.Children.Add(name);
        var about = Theme.T(Hangul.KeepAll(LabKindText.About(kind)), narrow ? 11.5 : 12, Theme.P.TextDim, Theme.Regular, false);
        about.TextWrapping = TextWrapping.Wrap;
        about.LineHeight = narrow ? 17 : 18;
        col.Children.Add(about);
        var card = new SmoothBorder
        {
            Background = on ? Theme.P.Hover : Theme.P.Card,
            BorderBrush = on ? Theme.P.Accent : Theme.P.CardLine,
            BorderThickness = new Thickness(on ? 1.5 : 1),
            CornerRadius = Radii.Card(12),
            Padding = narrow ? new Thickness(12, 12, 12, 13) : new Thickness(18, 16, 18, 18),
            MinHeight = narrow ? 0 : KindCardHeight,
            Margin = new Thickness(KindCardGap / 2, 0, KindCardGap / 2, 0),
            Cursor = on ? Cursors.Arrow : Cursors.Hand,
            Child = col,
        };
        if (on) return card;
        card.MouseEnter += (_, _) => card.Background = Theme.P.Hover;
        card.MouseLeave += (_, _) => card.Background = Theme.P.Card;
        card.MouseLeftButtonUp += (_, e) =>
        {
            NewExperiment(kind);
            e.Handled = true;
        };
        return card;
    }

    // ── the list ────────────────────────────────────────────────────────────────────────────────

    /// The sessions as on disk; the first time this window shows them, sessions left empty by a run that ended (a
    /// crash during 새 실험) are deleted.
    private void LoadLab()
    {
        labSessions = LabStore.All().ToList();
        if (labSwept) return;
        labSwept = true;
        var empty = labSessions.Where(s => LabSideList.Untouched(s) && s.Id != labView?.Session.Id).ToList();
        foreach (var s in empty) LabStore.Delete(s);
    }

    private void OnLabChanged()
    {
        if (Dispatcher.HasShutdownStarted) return;
        if (labView is { } v && !Directory.Exists(v.Session.Folder))
        {
            // deleted elsewhere (설정 > 데이터 > 실험실 기록): nothing left to show
            labView = null;
            if (v.Parent is Panel holder) holder.Children.Remove(v);
            v.Dispose();
            if (labSide) NewExperiment();
        }
        foreach (var gone in labRunning.Where(x => !Directory.Exists(x.Value.Session.Folder)).ToList())
        {
            labRunning.Remove(gone.Key);
            gone.Value.Dispose();
        }
        if (!labSide) return;
        labSessions = LabStore.All().ToList();
        BuildList();
    }

    /// 디자인 실험실 switched off or on in the settings (a save may come from any thread): the switch shows or goes, and
    /// the lab side with it.
    private void OnSettingsSaved()
    {
        if (Dispatcher.HasShutdownStarted) return;
        Dispatcher.BeginInvoke(() =>
        {
            bool on = Settings.Current.LabOn;
            sideSwitchRow.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            if (!on && labSide) SetSide(false);
        });
    }

    private IEnumerable<LabSession> LabMatches()
    {
        var q = new Query(find.Text);
        return LabSideList.Groups(labSessions, s => q.IsEmpty || Matcher.Score(q, new MatchTarget(SessionTitle(s))) > 0).SelectMany(g => g.Sessions);
    }

    private void BuildLabList()
    {
        var q = new Query(find.Text);
        var groups = LabSideList.Groups(labSessions, s => q.IsEmpty || Matcher.Score(q, new MatchTarget(SessionTitle(s))) > 0);
        foreach (var (kind, sessions) in groups)
        {
            var label = Theme.T(LabKindText.Name(kind), 11, Theme.P.TextFaint, Theme.Regular, false);
            label.VerticalAlignment = VerticalAlignment.Center;
            list.Children.Add(new Border { Child = label, Height = 30, Margin = new Thickness(16, list.Children.Count > 0 ? 6 : 2, 12, 2) });
            foreach (var s in sessions) list.Children.Add(LabItem(s));
        }
        if (groups.Count > 0) return;
        var none = Theme.T(Hangul.KeepAll(q.IsEmpty ? Tr("지난 실험이 없습니다. 새 실험으로 시작하세요.", "No experiments yet. Start with New experiment.") : Tr("검색된 실험 없음", "No matching experiments")), 12, Theme.P.TextFaint, null, false);
        none.TextWrapping = TextWrapping.Wrap;
        none.Margin = new Thickness(18, 6, 18, 4);
        list.Children.Add(none);
    }

    private static string SessionTitle(LabSession s) => LabHomeBlocks.Title(s);

    private bool LabBusy(LabSession s) => labRunning.ContainsKey(s.Id) || (labView?.Session.Id == s.Id && labView.Busy) || s.Status == LabStatus.Running;

    /// The turning ring before a running experiment in the list.
    private const double BusyRing = 10;

    /// One session on one line, as a conversation's: a ring while it runs, its name, its model and when it was made; ⋯
    /// and 지우기 (two clicks) under the pointer.
    private SmoothBorder LabItem(LabSession s)
    {
        bool on = labView?.Session.Id == s.Id, busy = LabBusy(s);
        bool filled = on && UiStyle.Dew;
        Brush ink = filled ? Palette.OffWhiteBrush : Theme.P.Text, faint = filled ? Palette.OffWhiteBrush : Theme.P.TextFaint, mark = filled ? Palette.OffWhiteBrush : Theme.P.Accent;
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        if (busy)
            g.Children.Add(new WorkRing(BusyRing, 1.6, mark) { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, ToolTip = Tr("실행 중", "Running") });
        FrameworkElement title = labRenaming == s.Id ? LabRenameBox(s) : Theme.T(SessionTitle(s), 13, ink, on ? Theme.Semi : Theme.Regular);
        title.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(title, 1);
        g.Children.Add(title);
        string sub = busy ? Tr("실행 중", "Running") : ShortWho(s.Ai.Model) + " · " + Engine.Ago(s.Created);
        var meta = Theme.T(sub, 11, faint, Theme.Regular, false);
        meta.VerticalAlignment = VerticalAlignment.Center;
        meta.Margin = new Thickness(8, 1, 0, 0);
        Grid.SetColumn(meta, 2);
        g.Children.Add(meta);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0), Visibility = Visibility.Collapsed };
        buttons.Children.Add(SmallButton(More, Tr("더보기", "More"), b => menu.Open(LabActions(s, b), b)));
        bool armed = false;
        buttons.Children.Add(SmallButton(G.Delete, Tr("실험 삭제", "Delete experiment"), b =>
        {
            if (!armed)
            {
                armed = true;
                ((TextBlock)b.Child).Foreground = Theme.P.Danger;
                b.ToolTip = Tr("한 번 더 누르면 삭제됩니다.", "Click again to delete.");
                ShowToast(Tr("한 번 더 누르면 실험이 삭제됩니다.", "Click again to delete this experiment."));
                return;
            }
            DeleteSession(s);
        }));
        if (filled)
            foreach (var b in buttons.Children.OfType<SmoothBorder>())
                if (b.Child is TextBlock glyph) glyph.Foreground = Palette.OffWhiteBrush;
        Grid.SetColumn(buttons, 3);
        g.Children.Add(buttons);
        double inset = UiStyle.Dew ? DewTones.SideInset : 8;
        var item = new SmoothBorder
        {
            Height = 32,
            CornerRadius = Radii.Row(8),
            Margin = new Thickness(inset, 0, inset, 0),
            Padding = new Thickness(10, 0, 6, 0),
            Background = on ? Theme.P.Selected : Brushes.Transparent,
            Cursor = Cursors.Hand,
            Child = g,
            ToolTip = SessionTitle(s),
        };
        if (filled) DewTones.Select(item, true);
        item.MouseEnter += (_, _) =>
        {
            if (!on) item.Background = Theme.P.Hover;
            if (labRenaming == s.Id) return;
            buttons.Visibility = Visibility.Visible;
            meta.Visibility = Visibility.Collapsed;
        };
        item.MouseLeave += (_, _) =>
        {
            if (!on) item.Background = Brushes.Transparent;
            buttons.Visibility = Visibility.Collapsed;
            meta.Visibility = Visibility.Visible;
        };
        item.MouseLeftButtonUp += (_, e) =>
        {
            if (labRenaming == s.Id) return;
            OpenSession(s);
            e.Handled = true;
        };
        item.MouseRightButtonUp += (_, e) =>
        {
            menu.Open(LabActions(s, null));
            e.Handled = true;
        };
        return item;
    }

    /// A session's ⋯ (its row, its right-click, the bar): 이름 바꾸기, 지우기 (asked once more).
    private List<ActionItem> LabActions(LabSession s, FrameworkElement? anchor) => new()
    {
        new() { Title = Tr("이름 바꾸기", "Rename"), Glyph = Rename, Run = () => StartLabRename(s) },
        new() { Title = "" },
        new()
        {
            Title = Tr("삭제", "Delete"),
            Glyph = G.Delete,
            Danger = true,
            Run = () => Dispatcher.BeginInvoke(() => menu.Open(new List<ActionItem>
            {
                new() { Title = Tr($"‘{SessionTitle(s)}’ 삭제", $"Delete ‘{SessionTitle(s)}’"), Glyph = G.Delete, Danger = true, Run = () => DeleteSession(s) },
                new() { Title = Tr("취소", "Cancel"), Glyph = G.Close },
            }, anchor)),
        },
    };

    /// A session and its files go (its run stops first); when it was shown, 새 실험 takes its place.
    private void DeleteSession(LabSession s)
    {
        if (labRunning.Remove(s.Id, out var running)) running.Dispose();
        bool shown = labView?.Session.Id == s.Id;
        if (shown && labView is { } v)
        {
            labView = null;
            labCts?.Cancel();
            if (v.Parent is Panel holder) holder.Children.Remove(v);
            v.Dispose();
        }
        LabStore.Delete(s);
        if (shown && labSide) NewExperiment();
    }

    private void StartLabRename(LabSession s)
    {
        if (renaming is not null) return;
        if (!labSide) SetSide(true);
        find.Clear();
        labRenaming = s.Id;
        BuildList();
    }

    /// A session's name being changed on its row: Enter keeps it, Esc or an empty name leaves it.
    private SmoothBorder LabRenameBox(LabSession s)
    {
        var box = new TextBox
        {
            Text = s.Title,
            FontFamily = Theme.Sans,
            FontSize = 13,
            Foreground = Theme.P.Text,
            CaretBrush = Theme.P.Accent,
            SelectionBrush = Theme.P.Selection,
            SelectionOpacity = 1,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center,
            Padding = new Thickness(0),
            MaxLength = 120,
            Template = Launcher.BareTextBox(),
        };
        bool done = false;
        void End(bool keep)
        {
            if (done) return;
            done = true;
            renaming = null;
            labRenaming = null;
            string name = box.Text.Trim();
            if (keep && name.Length > 0 && name != s.Title)
            {
                s.Title = name;
                ((ILabHost)this).Saved(s); // the list is built again on LabStore.Changed
            }
            BuildList();
            Header();
        }
        box.PreviewKeyDown += (_, e) =>
        {
            if (e.Key is not (Key.Enter or Key.Escape)) return;
            End(e.Key == Key.Enter);
            e.Handled = true;
        };
        box.LostKeyboardFocus += (_, _) => End(true);
        Dispatcher.BeginInvoke(() =>
        {
            box.Focus();
            box.SelectAll();
        }, System.Windows.Threading.DispatcherPriority.Loaded);
        renaming = box; // the list isn't drawn again while it is typed in
        return new SmoothBorder
        {
            Child = box,
            Background = Theme.P.Card,
            BorderBrush = Theme.P.Accent,
            BorderThickness = new Thickness(1),
            CornerRadius = Radii.Control(6),
            Padding = new Thickness(4, 2, 6, 3),
            Margin = new Thickness(-5, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
    }

    // ── the bar and the keys ────────────────────────────────────────────────────────────────────

    /// The lab's bar: 새 실험 before a start; after it the session's name, its kind faint after it, the screen's own
    /// tools, 보드로 보내기 while the session has a result, 채팅 while the chat is folded away, and ⋯.
    private void LabHeader()
    {
        titleBadge.Content = null;
        tools.Children.Clear();
        shownTitle = "";
        if (labView is not { } v || (labFresh && !v.Started))
        {
            title.Text = Tr("새 실험", "New experiment");
            where.Text = "";
            return;
        }
        title.Text = SessionTitle(v.Session);
        where.Text = LabKindText.Name(v.Session.Kind);
        foreach (var tool in v.BarTools)
        {
            if (tool.Parent is Panel was) was.Children.Remove(tool);
            System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(tool, true);
            tools.Children.Add(tool);
        }
        AddLabBoardKey(v);
        if (v.Started && !labSplit)
        {
            var chatKey = new LabGhostButton(G.Chat, labChatOpen ? Tr("채팅 닫기", "Close chat") : Tr("채팅", "Chat"), ToggleLabChat);
            System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(chatKey, true);
            tools.Children.Add(chatKey);
        }
        tools.Children.Add(SmallButton(More, Tr("더보기", "More"), b => menu.Open(LabActions(v.Session, b), b)));
    }

    /// The lab side's keys: Ctrl+N 새 실험, Ctrl+O files for the screen, Esc stops what runs, Ctrl+V hands copied files
    /// or a picture to the screen (copied text stays a text field's paste).
    private bool LabKey(Key key, bool ctrl)
    {
        if (renaming is { IsKeyboardFocused: true }) return false;
        switch (key)
        {
            case Key.N when ctrl:
                NewExperiment();
                return true;
            case Key.O when ctrl:
                LabPickFiles();
                return true;
            case Key.Escape when (labCts is not null || labView?.Busy == true) && !find.IsKeyboardFocused: // the find box takes its own Esc first
                LabStop();
                return true;
            case Key.V when ctrl && !(Keyboard.FocusedElement is TextBox && ClipboardHasText()) && ChatAttach.FromClipboard() is { } pasted:
                LabTake(pasted);
                return true;
            default:
                return false;
        }
    }

    /// Text on the clipboard goes into the field being typed in; files or a picture (which a field can't take) go to the
    /// screen even from a field.
    private static bool ClipboardHasText()
    {
        try
        {
            return Clipboard.ContainsText();
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            return false;
        }
    }

    /// Files dropped, pasted or picked: the screen takes them first (a reference, a capture); else they wait under the
    /// composer for the next words to it.
    private void LabTake(IReadOnlyList<string> paths)
    {
        if (labView is not { } v || paths.Count == 0) return;
        if (v.Accept(paths)) return;
        if (labFoot.Visibility == Visibility.Visible)
        {
            int skipped = ChatAttach.Add(labFiles, paths);
            if (skipped > 0) ShowToast(ChatAttach.Skipped(skipped));
            ShowLabFiles();
            labInput.Focus();
            return;
        }
        ShowToast(Tr("이 화면에 넣을 수 없는 파일입니다", "These files cannot be used here"));
    }

    private void LabPickFiles()
    {
        if (ChatAttach.Pick(this) is { } picked) LabTake(picked);
    }

    // ── ILabHost ────────────────────────────────────────────────────────────────────────────────
    Window ILabHost.Owner => this;

    void ILabHost.Toast(string text) => ShowToast(text);

    void ILabHost.Saved(LabSession session)
    {
        LabStore.Save(session); // LabStore.Changed builds the list again
        LabEndCard(session);
        if (labView?.Session.Id == session.Id)
        {
            if (labView.Started && labChat.Parent is null) LayoutLab(); // it has just started: the chat comes beside it
            if (labSide) Header();
            PaintLabComposer();
        }
        else if (labRunning.TryGetValue(session.Id, out var off) && !off.Busy)
        {
            // a screen run off-screen ended: it is opened again from its saved session
            labRunning.Remove(session.Id);
            off.Dispose();
            if (labSide) BuildList();
        }
    }

    /// When each run seen running (ILabHost.Saved) started, by session.
    private readonly Dictionary<string, DateTime> labRunsSince = new();

    /// A run that ended done or failed while the window isn't in front (hidden by HideWhileLabWorks, down, or behind
    /// another window) gets a card (Notices.LabEnded) whose click opens the experiment; one stopped by hand gets none.
    private void LabEndCard(LabSession s)
    {
        if (s.Status == LabStatus.Running)
        {
            labRunsSince.TryAdd(s.Id, DateTime.UtcNow);
            return;
        }
        if (!labRunsSince.Remove(s.Id, out var since) || s.Status is not (LabStatus.Done or LabStatus.Failed)) return;
        if (IsVisible && IsActive && WindowState != WindowState.Minimized) return;
        string id = s.Id;
        Notices.LabEnded(s.Status == LabStatus.Done, LabHomeBlocks.Title(s), s.Error, DateTime.UtcNow - since, () =>
        {
            if (LabStore.All().FirstOrDefault(x => x.Id == id) is { } saved) host.OpenExperiment(saved);
        });
    }

    void ILabHost.Relayout(LabView view)
    {
        if (!ReferenceEquals(view, labView)) return;
        LayoutLab();
        if (labSide) Header();
        BuildList();
        PaintLabComposer();
    }

    void ILabHost.Open(string path) => ChatView.OpenMade(path);

    // ── QA ──────────────────────────────────────────────────────────────────────────────────────
    internal void OpenSessionForQa(LabSession s) => OpenSession(s);

    /// A screen made by the QA (a run that only says it runs) shown as a listed session's would be.
    internal void ShowViewForQa(LabView view)
    {
        if (!labSide) SetSide(true, show: false);
        LeaveView();
        labFresh = false;
        ShowView(view);
    }

    /// 채팅 on the bar pressed; every ended step of the chat opened.
    internal void ToggleLabChatForQa() => ToggleLabChat();

    internal void OpenLabStepsForQa() => labChat.OpenAllForQa();

    /// The chat beside the screen (not folded away) and the composer at its foot.
    internal (bool split, bool chatShown, bool footInChat) LabChatForQa => (labSplit, labChat.IsVisible, labFootInChat);

    /// The bar's tools as they read: a lab button's word, another's tip.
    internal IEnumerable<string> LabBarForQa => tools.Children.OfType<FrameworkElement>().Select(t => t is LabGhostButton b ? b.Label : t.ToolTip?.ToString() ?? "?");

    internal void CaptureLabMenuForQa(LabSession s, string file)
    {
        menu.Open(LabActions(s, title), title);
        menu.Capture(file);
        menu.Close();
    }
}
