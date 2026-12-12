using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Bloom.Board.App;
using Bloom.Board.Core;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui.Board;

/// The board chat in its window over the board's right edge (BoardChatBubble): [AI | 팀]. The AI tab is the board AI's stream (the prompts, its answers, a notice with
/// [AI 작업 실행 취소] per batch it made; the tool it is calling only on the status line) and a composer that sends the
/// cards sent with AI에게 보내기 or the selected ones along; the
/// 팀 tab is the chat kept with a shared board, with @card mentions. A bubble can go onto the board: by its 보드로 보내기
/// button (to the middle of what is in sight) or dragged there (BoardChatDragPayload). A line of the board AI's that
/// points to a live card holds it live (BoardChatPanel.Surfaces.cs). BoardManager and its AI raise their events on
/// whatever thread did the work, so every handler here only posts to the dispatcher.
internal sealed partial class BoardChatPanel : Border, IDisposable
{
    private const string AiKey = "ai", TeamKey = "team";

    /// The ⋯ of the icon font (the board header's 더보기 uses the same one).
    private const char MoreGlyph = '';

    /// Messages drawn at once; older ones come in by this many more on 이전 대화 더 보기.
    private const int PageSize = 120;

    /// How far the pointer moves with the button down before a bubble is dragged: under it a press is a click.
    private const double DragThreshold = 6;

    /// A message bubble's widest, as a share of the room across the feed (with the narrowest chat window: 222).
    private const double BubbleShare = 0.8;
    private const double MinBubbleWidth = 222;

    /// The feed's sides (each message row's margin): what the bubbles' share is taken of is the window's width less these.
    private const double FeedSides = 24;
    private const int MaxMentionRows = 6;
    private const int MaxMentionQuery = 24;
    private const int MaxLinkChips = 3;
    private const int MaxMessageLength = 4000;

    /// Messages of one author closer together than this share a header.
    private const long GroupGapMs = 5 * 60 * 1000;

    private readonly BoardUiState state;
    private readonly string boardId;
    private readonly Feed ai = new(true), team = new(false);
    private readonly Segmented tabs;
    private readonly SmoothBorder statusPill, moreButton, aiSend, mentionCard;
    private readonly Ellipse statusDot;
    private readonly TextBlock statusText, confirmText, contextText, aiHint, teamHint;
    private readonly Border confirmBar, contextClear;
    private readonly StackPanel aiComposer, teamComposer;
    private readonly TextBox aiBox, teamBox;
    private readonly StackPanel mentionList = new();
    private readonly PopupMenu menu = new();
    private List<BoardItem> mentionMatches = [];
    private BoardCanvasColors colors = BoardCanvasColors.FromTheme();
    private Feed? clearing;
    private string? mentionItemId, mentionLabel, lastTool;
    private int mentionIndex, mentionStart = -1, sendCount;
    private double bubbleMaxWidth = MinBubbleWidth;
    private bool active, running, starting, mentionDismissed, disposed;

    /// `pictures`: the window's decoded pictures, for the live cards in the AI tab.
    public BoardChatPanel(BoardUiState state, BoardLodCache? pictures = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        this.state = state;
        this.pictures = pictures;
        boardId = state.BoardId;
        running = state.Manager.Ai.ActiveOn(boardId) is not null;

        // ── the top line: [AI | 팀], what is going on, ⋯, close ──
        tabs = new Segmented(new (string value, string label)[] { (AiKey, "AI"), (TeamKey, Tr("팀", "Team")) }, AiKey);
        tabs.Picked += OnTabPicked;
        statusDot = new Ellipse { Width = 6, Height = 6, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
        statusText = Theme.T("", 11, Theme.P.TextDim, Theme.Medium);
        var statusRow = new StackPanel { Orientation = Orientation.Horizontal };
        statusRow.Children.Add(statusDot);
        statusRow.Children.Add(statusText);
        statusPill = new SmoothBorder
        {
            Child = statusRow,
            Background = Theme.P.Well,
            CornerRadius = Radii.Control(7),
            Padding = new Thickness(8, 3, 9, 4),
            MaxWidth = 150,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetLiveSetting(statusPill, AutomationLiveSetting.Polite);
        statusPill.MouseLeftButtonUp += OnStatusClicked;
        moreButton = BoardPanelKit.IconButton(MoreGlyph, Tr("더보기", "More"), OpenMore, size: 26, glyphSize: 12);
        moreButton.Margin = new Thickness(4, 0, 0, 0);
        var close = BoardPanelKit.IconButton(G.Close, Tr("닫기", "Close"), () => this.state.SetChatOpen(false), size: 26, glyphSize: 10);

        var head = new Grid { Margin = new Thickness(12, 10, 8, 6) };
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.Children.Add(tabs);
        Grid.SetColumn(statusPill, 1);
        head.Children.Add(statusPill);
        Grid.SetColumn(moreButton, 2);
        head.Children.Add(moreButton);
        Grid.SetColumn(close, 3);
        head.Children.Add(close);

        // ── 대화 비우기 asks once more, in place ──
        confirmText = BoardPanelKit.Wrapped("", 12, Theme.P.Text);
        var confirmButtons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        var confirmYes = BoardPanelKit.TextButton(Tr("비우기", "Clear"), ConfirmClear, G.Delete, ButtonTone.Danger);
        confirmYes.Margin = new Thickness(0, 0, 6, 0);
        confirmButtons.Children.Add(confirmYes);
        confirmButtons.Children.Add(BoardPanelKit.TextButton(Tr("취소", "Cancel"), HideConfirm));
        var confirmBody = new StackPanel();
        confirmBody.Children.Add(confirmText);
        confirmBody.Children.Add(confirmButtons);
        confirmBar = new Border
        {
            Child = confirmBody,
            Background = Theme.P.Well,
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(12, 10, 12, 10),
            Margin = new Thickness(12, 0, 12, 6),
            Visibility = Visibility.Collapsed,
        };

        // ── the AI composer: what goes along, the prompt, 전송 or 중지 ──
        contextText = Theme.T("", 11, Theme.P.TextDim, Theme.Medium);
        var contextIcon = Theme.Glyph(G.Tag, 10, Theme.P.TextDim);
        contextIcon.Margin = new Thickness(0, 0, 5, 0);
        contextClear = new Border
        {
            Child = Theme.Glyph(G.Close, 8, Theme.P.TextDim),
            Background = Brushes.Transparent,
            Padding = new Thickness(5, 2, 1, 1),
            Cursor = Cursors.Hand,
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = Tr("보낸 카드 빼기", "Remove sent cards"),
            Visibility = Visibility.Collapsed,
        };
        AutomationProperties.SetName(contextClear, Tr("보낸 카드 빼기", "Remove sent cards"));
        contextClear.MouseLeftButtonUp += OnContextClearClicked;
        var contextRow = new StackPanel { Orientation = Orientation.Horizontal };
        contextRow.Children.Add(contextIcon);
        contextRow.Children.Add(contextText);
        contextRow.Children.Add(contextClear);
        var contextChip = new SmoothBorder
        {
            Child = contextRow,
            Background = Theme.P.Well,
            CornerRadius = Radii.Control(7),
            Padding = new Thickness(8, 3, 9, 4),
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 0, 0, 6),
        };
        aiBox = BoardPanelKit.TextInput("", true);
        aiBox.MaxHeight = 96;
        aiBox.MaxLength = MaxMessageLength;
        AutomationProperties.SetName(aiBox, Tr("AI에게 요청하기", "Ask the AI"));
        aiBox.PreviewKeyDown += OnAiKey;
        aiBox.TextChanged += OnAiTextChanged;
        aiHint = Hint(Tr("AI에게 요청하기", "Ask the AI"));
        aiSend = RoundButton(OnAiSendClicked);
        aiComposer = new StackPanel { Margin = new Thickness(12, 6, 12, 12) };
        aiComposer.Children.Add(contextChip);
        aiComposer.Children.Add(ComposerRow(aiBox, aiHint, aiSend));

        // ── the team composer: the @ list over it, the message, @, 전송 ──
        mentionCard = new SmoothBorder
        {
            Child = mentionList,
            BorderThickness = new Thickness(1),
            CornerRadius = Radii.Menu(8),
            Padding = new Thickness(4),
            Margin = new Thickness(0, 0, 0, 6),
            Visibility = Visibility.Collapsed,
        };
        teamBox = BoardPanelKit.TextInput("", true);
        teamBox.MaxHeight = 96;
        teamBox.MaxLength = MaxMessageLength;
        AutomationProperties.SetName(teamBox, Tr("메시지 보내기", "Send a message"));
        teamBox.PreviewKeyDown += OnTeamKey;
        teamBox.TextChanged += OnTeamTextChanged;
        teamHint = Hint(Tr("메시지 보내기", "Send a message"));
        var at = new SmoothBorder
        {
            Width = 28,
            Height = 28,
            CornerRadius = Radii.Control(7, 28),
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand,
            Margin = new Thickness(4, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Bottom,
            ToolTip = Tr("카드 멘션", "Mention a card"),
            Child = new TextBlock
            {
                Text = "@",
                FontFamily = Theme.Sans,
                FontSize = 13.5,
                FontWeight = Theme.Medium,
                Foreground = Theme.P.TextDim,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            },
        };
        AutomationProperties.SetName(at, Tr("카드 멘션", "Mention a card"));
        at.MouseEnter += (_, _) => at.Background = Theme.P.Hover;
        at.MouseLeave += (_, _) => at.Background = Brushes.Transparent;
        at.MouseLeftButtonUp += OnAtClicked;
        var teamSend = RoundButton(OnTeamSendClicked);
        PaintSend(teamSend, G.Send, Tr("전송", "Send"), stop: false);
        teamComposer = new StackPanel { Margin = new Thickness(12, 6, 12, 12) };
        teamComposer.Children.Add(mentionCard);
        teamComposer.Children.Add(ComposerRow(teamBox, teamHint, teamSend, at));

        var feeds = new Grid();
        feeds.Children.Add(ai.Scroll);
        feeds.Children.Add(team.Scroll);
        var composers = new Grid();
        composers.Children.Add(aiComposer);
        composers.Children.Add(teamComposer);

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.Children.Add(head);
        Grid.SetRow(confirmBar, 1);
        root.Children.Add(confirmBar);
        Grid.SetRow(feeds, 2);
        root.Children.Add(feeds);
        Grid.SetRow(composers, 3);
        root.Children.Add(composers);
        Child = root;

        state.SelectionChanged += OnSelectionChanged;
        state.AiContextChanged += OnSelectionChanged;
        state.AiBoxFocusRequested += OnAiBoxFocusRequested;
        state.Manager.ChatAppended += OnTeamAppended;
        state.Manager.ShareStatusChanged += OnShareStatus;
        state.Manager.Ai.MessageAppended += OnAiMessage;
        state.Manager.Ai.ToolUsed += OnAiTool;
        state.Manager.Ai.UndoAvailable += OnAiUndo;
        state.Manager.Ai.RunChanged += OnAiRun;
        state.Manager.Ai.DraftChanged += OnAiDraft;
        state.Manager.UiChat.Changed += OnUiChatChanged;
        state.Manager.UiEvents.StateChanged += OnUiActionState;
        state.SnapshotChanged += OnBoardChanged;

        PaintMentionCard();
        UpdateContext();
        UpdateAiSend();
        SyncTab();
    }

    private Feed Current => state.ChatTab == BoardChatTab.Ai ? ai : team;

    /// Shown or not. A hidden pane reads no history and counts what arrives as unread.
    public void SetActive(bool on)
    {
        if (disposed) return;
        active = on;
        if (!on)
        {
            HideMention();
            menu.Close();
        }
        SyncTab();
    }

    /// The chat window is `width` wide now: the message bubbles may be as wide as its share of that, a live card's bubble
    /// takes the row but its 보드로 보내기 button, and the loaded conversations are drawn again when that moved.
    public void SetWidth(double width)
    {
        if (disposed) return;
        double next = Math.Max(MinBubbleWidth, Math.Round((width - FeedSides) * BubbleShare));
        double live = Math.Max(MinSurfaceWidth, Math.Round(width - FeedSides - SurfaceSendRoom));
        if (Math.Abs(next - bubbleMaxWidth) < 1 && Math.Abs(live - surfaceWidth) < 1) return;
        bubbleMaxWidth = next;
        surfaceWidth = live;
        if (ai.Loaded) Render(ai, keepPlace: true);
        if (team.Loaded) Render(team, keepPlace: true);
    }

    /// The theme or the style changed: the bubbles, badges and chips drawn again in it.
    public void Repaint()
    {
        if (disposed) return;
        colors = BoardCanvasColors.FromTheme();
        RestyleSurfaces();
        RestyleDrafts();
        if (ai.Loaded) Render(ai, keepPlace: true);
        if (team.Loaded) Render(team, keepPlace: true);
        PaintMentionCard();
        UpdateAiSend();
        UpdateStatus();
    }

    public void Dispose()
    {
        if (disposed) return;
        DisposeSurfaces(); // first: what is typed in them is written while the pane still stands
        ClearDrafts();
        disposed = true;
        state.Manager.UiChat.Changed -= OnUiChatChanged;
        state.Manager.UiEvents.StateChanged -= OnUiActionState;
        state.SnapshotChanged -= OnBoardChanged;
        state.SelectionChanged -= OnSelectionChanged;
        state.AiContextChanged -= OnSelectionChanged;
        state.AiBoxFocusRequested -= OnAiBoxFocusRequested;
        contextClear.MouseLeftButtonUp -= OnContextClearClicked;
        state.Manager.ChatAppended -= OnTeamAppended;
        state.Manager.ShareStatusChanged -= OnShareStatus;
        state.Manager.Ai.MessageAppended -= OnAiMessage;
        state.Manager.Ai.ToolUsed -= OnAiTool;
        state.Manager.Ai.UndoAvailable -= OnAiUndo;
        state.Manager.Ai.RunChanged -= OnAiRun;
        state.Manager.Ai.DraftChanged -= OnAiDraft;
        tabs.Picked -= OnTabPicked;
        statusPill.MouseLeftButtonUp -= OnStatusClicked;
        aiBox.PreviewKeyDown -= OnAiKey;
        aiBox.TextChanged -= OnAiTextChanged;
        teamBox.PreviewKeyDown -= OnTeamKey;
        teamBox.TextChanged -= OnTeamTextChanged;
        menu.Close();
    }

    // ── from the manager's threads to this one ──────────────────────────────────────────────────

    /// `action` on the UI thread, unless the pane is gone by then.
    private void Post(Action action)
    {
        if (disposed) return;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (!disposed) action();
        }));
    }

    private void OnTeamAppended(BoardChatAppended e)
    {
        if (e.BoardId != boardId) return;
        var message = e.Message;
        Post(() => Accept(team, message));
    }

    private void OnShareStatus(BoardShareStatus e)
    {
        if (e.BoardId != boardId) return;
        Post(UpdateStatus);
    }

    private void OnAiMessage(BoardAiMessage e)
    {
        if (e.BoardId != boardId) return;
        var message = e.Message;
        Post(() => Accept(ai, message));
    }

    private void OnAiTool(BoardAiToolBadge e)
    {
        if (e.BoardId != boardId) return;
        string tool = BoardAiCoordinator.ToolName(e.Tool);
        Post(() =>
        {
            lastTool = tool;
            UpdateStatus();
        });
    }

    /// A batch of the run can be taken back. Its notice comes as a message too, but only the first time a batch is
    /// told: a later call under the same batch changes the notice's words here.
    private void OnAiUndo(BoardAiUndo e)
    {
        if (e.BoardId != boardId) return;
        string id = BoardAiCoordinator.UndoMessagePrefix + e.BatchId;
        string summary = e.Summary;
        string? placed = PlacedCardOf(e);
        Post(() =>
        {
            if (placed is not null) placedCards[e.BatchId] = placed;
            if (!ai.Loaded) return;
            int at = ai.All.FindIndex(m => m.Id == id);
            if (at < 0)
            {
                Accept(ai, new BoardChatMessage(id, BoardAiCoordinator.UndoAuthorId, "AI", "host", summary, null, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
                return;
            }
            if (ai.All[at].Text == summary) return;
            ai.All[at] = ai.All[at] with { Text = summary };
            Render(ai, keepPlace: true);
        });
    }

    private void OnAiRun(BoardAiRunInfo e)
    {
        if (e.BoardId != boardId) return;
        Post(() =>
        {
            running = e.State == BoardAiRunState.Running;
            starting = false;
            if (!running) lastTool = null;
            if (e.State == BoardAiRunState.Failed) Note(ai, e.Error ?? Tr("AI 작업을 마치지 못했습니다.", "The AI task could not finish."));
            else if (e.State == BoardAiRunState.Stopped) Note(ai, Tr("AI 작업을 중지했습니다.", "The AI task was stopped."));
            UpdateAiSend();
            UpdateStatus();
            SyncSurfaceAgents();
        });
    }

    private void OnSelectionChanged()
    {
        if (!disposed) UpdateContext();
    }

    private void OnContextClearClicked(object sender, MouseButtonEventArgs e)
    {
        state.ClearAiContext();
        e.Handled = true;
    }

    /// AI에게 보내기 opened the chat: the caret goes to the prompt box once the window is laid out and shown.
    private void OnAiBoxFocusRequested() => Dispatcher.BeginInvoke(new Action(() =>
    {
        if (!disposed && aiBox.IsVisible) aiBox.Focus();
    }), DispatcherPriority.Loaded);

    // ── tabs and the status line ────────────────────────────────────────────────────────────────

    private void OnTabPicked(string key)
    {
        state.SetChatOpen(true, key == TeamKey ? BoardChatTab.Team : BoardChatTab.Ai);
        SyncTab();
    }

    private void SyncTab()
    {
        if (disposed) return;
        bool aiTab = state.ChatTab == BoardChatTab.Ai;
        string key = aiTab ? AiKey : TeamKey;
        if (tabs.Value != key) tabs.Set(key);
        ai.Scroll.Visibility = aiTab ? Visibility.Visible : Visibility.Collapsed;
        team.Scroll.Visibility = aiTab ? Visibility.Collapsed : Visibility.Visible;
        aiComposer.Visibility = aiTab ? Visibility.Visible : Visibility.Collapsed;
        teamComposer.Visibility = aiTab ? Visibility.Collapsed : Visibility.Visible;
        if (clearing is not null && clearing != Current) HideConfirm();
        if (aiTab) HideMention();
        if (active)
        {
            var feed = Current;
            EnsureLoaded(feed);
            feed.Unread = 0;
        }
        SyncDrafts();
        UpdateStatus();
    }

    /// The pill beside the tabs: the other tab's unread messages first (a click goes there), then a running AI turn,
    /// then how the tab shown stands (the board tools, the share).
    private void UpdateStatus()
    {
        if (disposed) return;
        bool aiTab = state.ChatTab == BoardChatTab.Ai;
        int unread = (aiTab ? team : ai).Unread;
        string text;
        Color dot;
        if (unread > 0)
        {
            text = aiTab ? Tr($"팀 새 메시지 {unread}개", $"{unread} new in Team") : Tr($"AI 새 메시지 {unread}개", $"{unread} new in AI");
            dot = colors.Accent;
        }
        else if (running || starting)
        {
            text = lastTool is null ? Tr("AI 작업 중", "AI working") : Tr($"AI 작업 중, {lastTool}", $"AI working · {lastTool}");
            dot = colors.Accent;
        }
        else if (aiTab)
        {
            bool tools = state.Manager.McpRunning;
            text = tools ? Tr("보드 도구 연결됨", "Board tools connected") : Tr("보드 도구 대기", "Board tools idle");
            dot = tools ? colors.Ok : colors.TextFaint;
        }
        else
        {
            bool shared = state.Manager.IsShared(boardId);
            text = shared ? Tr("공유 중", "Sharing") : Tr("공유 꺼짐", "Not shared");
            dot = shared ? colors.Ok : colors.TextFaint;
        }
        statusText.Text = text;
        statusDot.Fill = BoardPanelKit.Frozen(dot);
        statusPill.ToolTip = text;
        statusPill.Cursor = unread > 0 ? Cursors.Hand : Cursors.Arrow;
        AutomationProperties.SetName(statusPill, text);
        moreButton.Visibility = CanClear(Current) ? Visibility.Visible : Visibility.Hidden;
    }

    private void OnStatusClicked(object sender, MouseButtonEventArgs e)
    {
        bool aiTab = state.ChatTab == BoardChatTab.Ai;
        if ((aiTab ? team : ai).Unread == 0) return;
        OnTabPicked(aiTab ? TeamKey : AiKey);
        e.Handled = true;
    }

    // ── 대화 비우기 ─────────────────────────────────────────────────────────────────────────────

    /// A conversation can be emptied while nothing is writing to it: the AI's while no turn runs, the team's while
    /// the board is not shared (the guests would keep theirs).
    private bool CanClear(Feed feed) =>
        feed.Loaded && feed.All.Count > 0 && (feed.IsAi ? !running && !starting : !state.Manager.IsShared(boardId));

    private void OpenMore()
    {
        var feed = Current;
        if (!CanClear(feed)) return;
        menu.Open([new ActionItem { Title = Tr("대화 비우기", "Clear conversation"), Glyph = G.Delete, Danger = true, Run = () => AskClear(feed) }], moreButton);
    }

    private void AskClear(Feed feed)
    {
        if (disposed || !CanClear(feed)) return;
        clearing = feed;
        confirmText.Text = Hangul.KeepAll(feed.IsAi
            ? Tr("AI 대화 기록을 모두 지웁니다. 되돌릴 수 없습니다.", "This deletes the whole AI conversation. It cannot be undone.")
            : Tr("팀 대화 기록을 모두 지웁니다. 되돌릴 수 없습니다.", "This deletes the whole team conversation. It cannot be undone."));
        confirmBar.Visibility = Visibility.Visible;
    }

    private void HideConfirm()
    {
        clearing = null;
        confirmBar.Visibility = Visibility.Collapsed;
    }

    private void ConfirmClear()
    {
        var feed = clearing;
        HideConfirm();
        if (feed is null || !CanClear(feed)) return;
        try
        {
            BoardChatLog.Clear(feed.IsAi ? System.IO.Path.Combine(state.BoardDir, BoardAiCoordinator.AiChatFolder) : state.BoardDir);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Error("board chat clear", e);
            Note(feed, Tr("대화 기록을 지우지 못했습니다. 다시 시도가 필요합니다.", "Could not clear the conversation. Please try again."));
            return;
        }
        if (feed.IsAi) DisposeSurfaces(); // their lines are gone
        feed.All.Clear();
        feed.Ids.Clear();
        feed.FirstShown = 0;
        feed.Unread = 0;
        Render(feed, keepPlace: false);
        UpdateStatus();
    }

    // ── the feeds ───────────────────────────────────────────────────────────────────────────────

    /// One tab's conversation: every message read or heard of, the ones drawn (from FirstShown on) and its list.
    private sealed class Feed
    {
        public Feed(bool isAi)
        {
            IsAi = isAi;
            Scroll = new ScrollViewer
            {
                Content = Stack,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Template = Launcher.ThinScroll(),
                Focusable = false,
            };
        }

        public bool IsAi { get; }

        public List<BoardChatMessage> All { get; } = [];

        public HashSet<string> Ids { get; } = new(StringComparer.Ordinal);

        public StackPanel Stack { get; } = new() { Margin = new Thickness(12, 6, 12, 12) };

        public ScrollViewer Scroll { get; }

        public int FirstShown { get; set; }

        public int Unread { get; set; }

        public bool Loaded { get; set; }
    }

    private void EnsureLoaded(Feed feed)
    {
        if (feed.Loaded) return;
        feed.Loaded = true;
        bool failed = false;
        try
        {
            var history = feed.IsAi ? state.Manager.Ai.ReadChat(boardId) : state.Manager.ReadChat(boardId);
            foreach (var message in history)
                if (!IsToolBadge(message) && feed.Ids.Add(message.Id)) feed.All.Add(message);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or KeyNotFoundException or ObjectDisposedException)
        {
            Log.Error("board chat read", e);
            failed = true;
        }
        feed.FirstShown = Math.Max(0, feed.All.Count - PageSize);
        Render(feed, keepPlace: false);
        if (failed) Note(feed, Tr("이전 대화를 불러오지 못했습니다.", "Could not load the earlier conversation."));
    }

    /// A message that just arrived: drawn at the end of its feed when that is loaded (a feed not opened yet reads it
    /// from the log when it is), counted as unread while its tab is not the one looked at.
    private void Accept(Feed feed, BoardChatMessage message)
    {
        if (IsToolBadge(message)) return;
        bool mine = message.AuthorId == state.Manager.ActorId;
        if (feed.Loaded)
        {
            if (!feed.Ids.Add(message.Id)) return;
            bool stick = mine || NearEnd(feed);
            var previous = feed.All.Count > 0 ? feed.All[^1] : null;
            feed.All.Add(message);
            if (previous is null) Render(feed, keepPlace: false); // the empty state goes
            else AddRows(feed, message, previous);
            if (feed.IsAi) AfterAiMessage(message);
            if (stick) ScrollToEnd(feed);
        }
        bool looking = active && Current == feed;
        if (!looking && !mine) feed.Unread++;
        UpdateStatus();
    }

    /// A tool the AI called, as a board's AI log may still hold it from before: not shown, not counted (the status
    /// line names the tool while the turn runs).
    private static bool IsToolBadge(BoardChatMessage message) => message.AuthorId == BoardAiCoordinator.ToolAuthorId;

    private static bool NearEnd(Feed feed) => feed.Scroll.VerticalOffset >= feed.Scroll.ScrollableHeight - 48;

    private void ScrollToEnd(Feed feed) => Dispatcher.BeginInvoke(new Action(feed.Scroll.ScrollToEnd), DispatcherPriority.Loaded);

    private void Render(Feed feed, bool keepPlace)
    {
        double offset = feed.Scroll.VerticalOffset;
        bool atEnd = NearEnd(feed);
        var stack = feed.Stack;
        stack.Children.Clear();
        if (feed.All.Count == 0)
        {
            stack.Children.Add(EmptyState(feed));
            return;
        }
        if (feed.FirstShown > 0) stack.Children.Add(OlderButton(feed));
        BoardChatMessage? previous = null;
        for (int i = feed.FirstShown; i < feed.All.Count; i++)
        {
            AddRows(feed, feed.All[i], previous);
            previous = feed.All[i];
        }
        if (feed.IsAi) RedrawDrafts();
        if (keepPlace && !atEnd) feed.Scroll.ScrollToVerticalOffset(offset);
        else ScrollToEnd(feed);
    }

    private void AddRows(Feed feed, BoardChatMessage message, BoardChatMessage? previous)
    {
        DateTime when = TimeOf(message.CreatedAt);
        bool newDay = previous is null || TimeOf(previous.CreatedAt).Date != when.Date;
        if (newDay) feed.Stack.Children.Add(DayRow(when));
        bool sameSide = previous is not null && (feed.IsAi ? AiSide(previous) == AiSide(message) : previous.AuthorId == message.AuthorId);
        bool head = newDay || !sameSide || message.CreatedAt - previous!.CreatedAt > GroupGapMs;
        feed.Stack.Children.Add(feed.IsAi ? AiRow(message, head, when) : TeamRow(message, head, when));
    }

    /// In the AI stream the answers, the undo notices and the live cards are one side, the prompts the other.
    private static bool AiSide(BoardChatMessage message) =>
        message.AuthorId is BoardAiCoordinator.AiAuthorId or BoardAiCoordinator.UndoAuthorId or BoardAiCoordinator.UiAuthorId;

    private static DateTime TimeOf(long unixMs)
    {
        try
        {
            return DateTimeOffset.FromUnixTimeMilliseconds(unixMs).LocalDateTime;
        }
        catch (ArgumentOutOfRangeException)
        {
            return DateTime.Now;
        }
    }

    /// In Bloom's language, as the lab chat writes it: the PC's would put 오후 on an English screen of a Korean Windows.
    private static string Clock(DateTime when) => when.ToString("t", Culture);

    private static TextBlock DayRow(DateTime when)
    {
        DateTime today = DateTime.Now.Date;
        string label = when.Date == today ? Tr("오늘", "Today")
            : when.Date == today.AddDays(-1) ? Tr("어제", "Yesterday")
            : when.ToString("M", Culture);
        var row = Theme.T(label, 11, Theme.P.TextFaint, Theme.Regular, false);
        row.HorizontalAlignment = HorizontalAlignment.Center;
        row.Margin = new Thickness(0, 10, 0, 2);
        return row;
    }

    private static TextBlock EmptyState(Feed feed)
    {
        var words = BoardPanelKit.Wrapped(feed.IsAi
            ? Tr("보드에 필요한 작업을 AI에게 요청합니다. 선택한 카드는 요청과 함께 전달됩니다.", "Ask the AI for work on this board. The cards you selected go along with the request.")
            : Tr("아직 대화가 없습니다. 보드를 공유하면 참가자와 여기에서 이야기합니다.", "No messages yet. Once the board is shared, you talk with the people on it here."),
            12, Theme.P.TextDim, keepWords: true);
        words.TextAlignment = TextAlignment.Center;
        words.Margin = new Thickness(10, 36, 10, 0);
        return words;
    }

    private SmoothBorder OlderButton(Feed feed)
    {
        var button = BoardPanelKit.TextButton(Tr("이전 대화 더 보기", "Show earlier messages"), () =>
        {
            double before = feed.Scroll.ExtentHeight, offset = feed.Scroll.VerticalOffset;
            feed.FirstShown = Math.Max(0, feed.FirstShown - PageSize);
            Render(feed, keepPlace: true);
            // what was in sight stays in sight: the list grew above it by the height of the older messages
            Dispatcher.BeginInvoke(new Action(() => feed.Scroll.ScrollToVerticalOffset(offset + Math.Max(0, feed.Scroll.ExtentHeight - before))), DispatcherPriority.Loaded);
        });
        button.HorizontalAlignment = HorizontalAlignment.Center;
        button.Margin = new Thickness(0, 6, 0, 4);
        return button;
    }

    /// A line at the feed's end that is not part of the conversation (a turn that failed, a send that did not go).
    private void Note(Feed feed, string text)
    {
        if (disposed || !feed.Loaded) return;
        var words = BoardPanelKit.Wrapped(text, 11.5, Theme.P.TextDim, keepWords: true);
        words.TextAlignment = TextAlignment.Center;
        words.Margin = new Thickness(8, 8, 8, 2);
        AutomationProperties.SetLiveSetting(words, AutomationLiveSetting.Polite);
        if (feed.All.Count == 0) feed.Stack.Children.Clear();
        feed.Stack.Children.Add(words);
        ScrollToEnd(feed);
    }

    // ── bubbles ─────────────────────────────────────────────────────────────────────────────────

    private SmoothBorder Bubble(UIElement content, bool mine) => new()
    {
        Child = content,
        Background = mine ? Theme.P.UserBubble : UiStyle.Dew ? DewTones.Now.Card : Theme.P.Card,
        BorderBrush = mine ? Theme.P.AccentSoft : Theme.P.CardLine,
        BorderThickness = new Thickness(1),
        // the tail corner tells whose bubble it is; it is not one of Radii's roles
        CornerRadius = mine ? new CornerRadius(12, 12, 4, 12) : new CornerRadius(12, 12, 12, 4),
        Padding = new Thickness(11, 8, 11, 9),
        MaxWidth = bubbleMaxWidth,
    };

    private static TextBlock MessageText(string text) => new()
    {
        Text = text,
        FontFamily = Theme.Sans,
        FontSize = 12.5,
        LineHeight = 19,
        Foreground = Theme.P.Text,
        TextWrapping = TextWrapping.Wrap,
    };

    /// A bubble that can go onto the board: dragged there once the pointer has moved past DragThreshold (a press
    /// that moves less stays a click for the chips inside), or by its right-click menu. A live card's bubble passes its
    /// title line here, so its controls keep their own presses and drags; what is typed in it is written before it goes.
    private void MakeDraggable(FrameworkElement bubble, BoardChatDragPayload payload)
    {
        Point? pressed = null;
        bubble.ToolTip = Tr("보드로 드래그하여 붙이기", "Drag onto the board to attach");
        ToolTipService.SetInitialShowDelay(bubble, 800);
        bubble.PreviewMouseLeftButtonDown += (_, e) => pressed = e.GetPosition(bubble);
        bubble.PreviewMouseLeftButtonUp += (_, _) => pressed = null;
        bubble.PreviewMouseMove += (_, e) =>
        {
            if (pressed is not { } from) return;
            if (e.LeftButton != MouseButtonState.Pressed)
            {
                pressed = null;
                return;
            }
            if ((e.GetPosition(bubble) - from).Length <= DragThreshold) return;
            pressed = null;
            e.Handled = true;
            if (payload.SurfaceId is { } surfaceId) FlushSurface(surfaceId);
            try
            {
                DragDrop.DoDragDrop(bubble, new DataObject(BoardChatDragPayload.DragFormat, payload), DragDropEffects.Copy);
            }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException)
            {
                Log.Error("board chat drag", ex);
            }
        };
        bubble.MouseRightButtonUp += (_, e) =>
        {
            var send = new ActionItem { Title = Tr("보드로 보내기", "Send to board"), Glyph = G.NewWindow, Run = () => SendToBoard(payload) };
            menu.Open(payload.SurfaceId is null
                ? [send, new ActionItem { Title = Tr("복사", "Copy"), Glyph = G.Copy, Run = () => Launch.Copy(payload.Text) }]
                : [send]);
            e.Handled = true;
        };
    }

    /// [보드로 보내기]: the message becomes a card beside the one it names, else near the middle of the part of the
    /// board in sight; a live card moves to a free place there.
    private void SendToBoard(BoardChatDragPayload payload)
    {
        if (disposed) return;
        try
        {
            if (payload.SurfaceId is { } surfaceId)
            {
                SendSurfaceToBoard(surfaceId);
                return;
            }
            Point at = BoardPanelKit.SendTarget(state, this, sendCount++, payload.MentionItemId);
            state.DropChatMessageAt(payload, at.X, at.Y);
        }
        catch (Exception e) when (e is ObjectDisposedException or KeyNotFoundException or IOException or UnauthorizedAccessException)
        {
            Log.Error("board chat send", e);
            Note(Current, Tr("보드로 보내지 못했습니다. 다시 시도가 필요합니다.", "Could not send it to the board. Please try again."));
        }
    }

    /// A bubble and its 보드로 보내기 button side by side, the button faint until the pointer is on the row.
    private StackPanel BubbleRow(SmoothBorder bubble, BoardChatDragPayload payload, bool mine)
    {
        var send = BoardPanelKit.IconButton(G.NewWindow, Tr("보드로 보내기", "Send to board"), () => SendToBoard(payload), size: 24, glyphSize: 11);
        send.VerticalAlignment = VerticalAlignment.Bottom;
        send.Margin = mine ? new Thickness(0, 0, 4, 0) : new Thickness(4, 0, 0, 0);
        send.Opacity = 0.6;
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = mine ? HorizontalAlignment.Right : HorizontalAlignment.Left, Background = Brushes.Transparent };
        if (mine) row.Children.Add(send);
        row.Children.Add(bubble);
        if (!mine) row.Children.Add(send);
        row.MouseEnter += (_, _) => send.Opacity = 1;
        row.MouseLeave += (_, _) => send.Opacity = 0.6;
        return row;
    }

    // ── the AI tab's rows ───────────────────────────────────────────────────────────────────────

    private FrameworkElement AiRow(BoardChatMessage message, bool head, DateTime when)
    {
        var panel = new StackPanel { Margin = new Thickness(0, head ? 10 : 4, 0, 0) };
        if (!AiSide(message))
        {
            if (head) panel.Children.Add(MineHeader(Clock(when)));
            var prompt = Bubble(MessageText(message.Text), mine: true);
            prompt.HorizontalAlignment = HorizontalAlignment.Right;
            panel.Children.Add(prompt);
            return panel;
        }

        if (head) panel.Children.Add(AiHeader(when));

        if (message.AuthorId == BoardAiCoordinator.UndoAuthorId)
        {
            panel.Children.Add(UndoCard(message));
            return panel;
        }

        if (BoardUiChatStore.SurfaceIdOf(message) is { } surfaceId)
        {
            panel.Children.Add(SurfaceSlot(surfaceId));
            return panel;
        }

        var links = LinksIn(message.Text);
        var payload = new BoardChatDragPayload(message.Id, "AI", message.Text, FromAi: true, SourceUrl: links.Count > 0 ? links[0].AbsoluteUri : null);
        // the bubble draws no Markdown: its marks come off, while a drag or a copy takes the text as written
        var bubble = Bubble(MessageText(MarkdownText.Plain(message.Text, keepLists: true)), mine: false);
        MakeDraggable(bubble, payload);
        panel.Children.Add(BubbleRow(bubble, payload, mine: false));
        if (links.Count > 0)
        {
            var chips = new WrapPanel { Margin = new Thickness(0, 5, 0, 0) };
            foreach (var link in links) chips.Children.Add(SourceChip(link));
            panel.Children.Add(chips);
        }
        return panel;
    }

    /// The AI's mark, name and time over its lines (and over what it is still writing).
    private static StackPanel AiHeader(DateTime when)
    {
        var mark = new SmoothBorder { Width = 18, Height = 18, CornerRadius = Radii.Row(5), Background = Theme.P.Tile, Child = Theme.Sparkle(10, Theme.P.TileFg), Margin = new Thickness(0, 0, 6, 0) };
        var name = Theme.T("AI", 12, Theme.P.Text, Theme.Semi, false);
        var time = Theme.T(Clock(when), 11, Theme.P.TextFaint, Theme.Regular, false);
        time.Margin = new Thickness(7, 0, 0, 0);
        var header = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 5) };
        header.Children.Add(mark);
        header.Children.Add(name);
        header.Children.Add(time);
        return header;
    }

    private static TextBlock MineHeader(string text)
    {
        var header = Theme.T(text, 11, Theme.P.TextFaint, Theme.Regular, false);
        header.HorizontalAlignment = HorizontalAlignment.Right;
        header.Margin = new Thickness(0, 0, 2, 5);
        return header;
    }

    /// The notice of a batch the AI applied, with [AI 작업 실행 취소] while the batch can still be taken back, and 카드로 가기
    /// when the live card it placed is out of sight.
    private SmoothBorder UndoCard(BoardChatMessage message)
    {
        var body = new StackPanel();
        body.Children.Add(BoardPanelKit.Wrapped(message.Text, 12, Theme.P.Text));
        var actions = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        if (BoardAiCoordinator.BatchIdOf(message) is { } batch && state.Manager.CanUndoAiBatch(boardId, batch))
        {
            var undo = BoardPanelKit.TextButton(Tr("AI 작업 실행 취소", "Undo AI work"), () => UndoBatch(batch), G.Undo);
            undo.Margin = new Thickness(0, 0, 12, 0);
            actions.Children.Add(undo);
        }
        if (PlacedOutOfSight(message) is { } cardId)
        {
            var go = GoToCard(cardId);
            go.VerticalAlignment = VerticalAlignment.Center;
            actions.Children.Add(go);
        }
        if (actions.Children.Count > 0) body.Children.Add(actions);
        return new SmoothBorder
        {
            Child = body,
            Background = Theme.P.Well,
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(11, 9, 11, 10),
            MaxWidth = bubbleMaxWidth + 28,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
    }

    private void UndoBatch(string batchId)
    {
        int undone;
        try
        {
            undone = state.Manager.UndoAiBatch(boardId, batchId).Count;
            state.RefreshSnapshot();
        }
        catch (Exception e) when (e is ObjectDisposedException or KeyNotFoundException or IOException or UnauthorizedAccessException)
        {
            Log.Error("board ai undo", e);
            Note(ai, Tr("AI 작업을 되돌리지 못했습니다. 다시 시도가 필요합니다.", "Could not undo the AI work. Please try again."));
            return;
        }
        Render(ai, keepPlace: true); // the notice loses its button
        Note(ai, undone > 0
            ? Tr("AI 작업을 되돌렸습니다. Ctrl+Z로 다시 적용할 수 있습니다.", "The AI work was undone. Ctrl+Z applies it again.")
            : Tr("이미 되돌린 작업입니다.", "This work was already undone."));
    }

    /// The web addresses an answer names, in order, each once.
    private static List<Uri> LinksIn(string text)
    {
        var links = new List<Uri>();
        if (!text.Contains("http", StringComparison.OrdinalIgnoreCase)) return links;
        foreach (string word in text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            int at = word.IndexOf("http", StringComparison.OrdinalIgnoreCase);
            if (at < 0) continue;
            string candidate = word[at..].TrimEnd('.', ',', ';', ':', '!', '?', ')', ']', '}', '>', '"', '\'', '*', '。', '、');
            if (BoardPanelKit.WebLink(candidate) is not { } link || links.Exists(l => l.AbsoluteUri == link.AbsoluteUri)) continue;
            links.Add(link);
            if (links.Count == MaxLinkChips) break;
        }
        return links;
    }

    private SmoothBorder SourceChip(Uri link)
    {
        var icon = Theme.Glyph(G.Link, 10, Theme.P.AccentText);
        icon.Margin = new Thickness(0, 0, 5, 0);
        var host = Theme.T(link.Host, 11, Theme.P.AccentText, Theme.Medium);
        host.TextDecorations = TextDecorations.Underline;
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(icon);
        row.Children.Add(host);
        var chip = new SmoothBorder
        {
            Child = row,
            Background = Theme.P.AccentSoft,
            CornerRadius = Radii.Control(6),
            Padding = new Thickness(8, 3, 9, 4),
            Margin = new Thickness(0, 0, 5, 5),
            MaxWidth = bubbleMaxWidth,
            Cursor = Cursors.Hand,
            ToolTip = link.AbsoluteUri,
        };
        AutomationProperties.SetName(chip, Tr($"출처 열기 ({link.Host})", $"Open source: {link.Host}"));
        chip.MouseLeftButtonUp += (_, e) =>
        {
            BoardPanelKit.OpenLink(link);
            e.Handled = true;
        };
        return chip;
    }

    // ── the team tab's rows ─────────────────────────────────────────────────────────────────────

    private StackPanel TeamRow(BoardChatMessage message, bool head, DateTime when)
    {
        bool mine = message.AuthorId == state.Manager.ActorId;
        var payload = new BoardChatDragPayload(message.Id, message.AuthorNick, message.Text, FromAi: false, MentionItemId: message.MentionItemId);
        var panel = new StackPanel { Margin = new Thickness(0, head ? 10 : 4, 0, 0) };
        if (head && mine) panel.Children.Add(MineHeader(message.AuthorNick + " · " + RoleLabel(message.Role) + " · " + Clock(when)));
        else if (head) panel.Children.Add(PeerHeader(message, when));
        var bubble = Bubble(TeamText(message), mine);
        MakeDraggable(bubble, payload);
        panel.Children.Add(BubbleRow(bubble, payload, mine));
        return panel;
    }

    private static string RoleLabel(string role) => role switch
    {
        "host" => Tr("호스트", "Host"),
        "edit" => Tr("편집", "Editor"),
        _ => Tr("보기", "Viewer"),
    };

    /// A peer's avatar badge, name, role and time over their bubbles.
    private StackPanel PeerHeader(BoardChatMessage message, DateTime when)
    {
        var avatar = new Border
        {
            Width = 20,
            Height = 20,
            CornerRadius = new CornerRadius(10),
            Background = BoardPanelKit.Frozen(colors.PeerBadgeBg),
            Margin = new Thickness(0, 0, 6, 0),
            Child = new TextBlock
            {
                Text = BoardPanelKit.Initials(message.AuthorNick),
                FontFamily = Theme.Sans,
                FontSize = 9,
                FontWeight = Theme.Semi,
                Foreground = BoardPanelKit.Frozen(colors.PeerBadgeText),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            },
        };
        var name = Theme.T(message.AuthorNick, 12, Theme.P.Text, Theme.Semi);
        name.MaxWidth = 110;
        var role = BoardPanelKit.Pill(RoleLabel(message.Role), Theme.P.TextDim, Theme.P.Well);
        role.Margin = new Thickness(6, 0, 0, 0);
        var time = Theme.T(Clock(when), 11, Theme.P.TextFaint, Theme.Regular, false);
        time.Margin = new Thickness(7, 0, 0, 0);
        var header = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 5) };
        header.Children.Add(avatar);
        header.Children.Add(name);
        header.Children.Add(role);
        header.Children.Add(time);
        return header;
    }

    /// A team message's words, its @mention drawn as a chip where the message names the card (after the words when
    /// the card has been renamed since).
    private TextBlock TeamText(BoardChatMessage message)
    {
        string text = message.Text;
        if (message.MentionItemId is not { Length: > 0 } mentioned) return MessageText(text);
        var card = state.FindLiveItem(mentioned);
        string label = card is null ? Tr("삭제된 카드", "Deleted card") : BoardPanelKit.CardLabel(card);
        string token = "@" + label;
        int at = card is null ? -1 : text.IndexOf(token, StringComparison.Ordinal);
        var block = MessageText("");
        var chip = new InlineUIContainer(MentionChip(label, card?.Id)) { BaselineAlignment = BaselineAlignment.Center };
        if (at < 0)
        {
            block.Inlines.Add(new Run(text + " "));
            block.Inlines.Add(chip);
            return block;
        }
        if (at > 0) block.Inlines.Add(new Run(text[..at]));
        block.Inlines.Add(chip);
        if (at + token.Length < text.Length) block.Inlines.Add(new Run(text[(at + token.Length)..]));
        return block;
    }

    /// @card in a message: a click brings the card into sight. A card deleted since is named so and takes no click.
    private SmoothBorder MentionChip(string label, string? itemId)
    {
        var words = Theme.T("@" + label, 12, BoardPanelKit.Frozen(colors.AccentChipText), Theme.Medium);
        var chip = new SmoothBorder
        {
            Child = words,
            Background = BoardPanelKit.Frozen(colors.AccentSoft),
            CornerRadius = Radii.Control(6),
            Padding = new Thickness(6, 1, 6, 2),
            Margin = new Thickness(1, 0, 1, 0),
            MaxWidth = bubbleMaxWidth - 30,
        };
        if (itemId is null) return chip;
        chip.Cursor = Cursors.Hand;
        chip.ToolTip = Tr("카드로 이동", "Go to the card");
        AutomationProperties.SetName(chip, Tr($"{label} 카드로 이동", $"Go to the card {label}"));
        chip.MouseLeftButtonUp += (_, e) =>
        {
            state.RequestFocusItem(itemId);
            e.Handled = true;
        };
        return chip;
    }

    // ── composers ───────────────────────────────────────────────────────────────────────────────

    private static TextBlock Hint(string text)
    {
        var hint = Theme.T(text, 12.5, Theme.P.TextFaint, Theme.Regular);
        hint.IsHitTestVisible = false;
        return hint;
    }

    /// The round button at a composer's end; PaintSend gives it its icon.
    private static SmoothBorder RoundButton(Action click)
    {
        var button = new SmoothBorder
        {
            Width = 30,
            Height = 30,
            CornerRadius = new CornerRadius(15),
            Cursor = Cursors.Hand,
            Margin = new Thickness(6, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Bottom,
        };
        button.MouseLeftButtonUp += (_, e) =>
        {
            click();
            e.Handled = true;
        };
        return button;
    }

    private static void PaintSend(SmoothBorder button, char glyph, string name, bool stop)
    {
        button.Background = stop ? Theme.P.DangerFill : Theme.P.Accent;
        button.Child = Theme.Glyph(glyph, 12, stop ? Theme.P.DangerInk : Theme.P.AccentInk);
        button.ToolTip = name;
        AutomationProperties.SetName(button, name);
    }

    /// A message box over its hint in a field, then the buttons at its end.
    private static Grid ComposerRow(TextBox box, TextBlock hint, params UIElement[] buttons)
    {
        var inner = new Grid();
        inner.Children.Add(hint);
        inner.Children.Add(box);
        var well = BoardPanelKit.Well(box, multiline: true, content: inner);
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.Children.Add(well);
        for (int i = 0; i < buttons.Length; i++)
        {
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(buttons[i], i + 1);
            row.Children.Add(buttons[i]);
        }
        return row;
    }

    /// What goes along with the next turn: the cards sent with AI에게 보내기 (with × to drop them), else the selection,
    /// else the whole board.
    private void UpdateContext()
    {
        int sent = state.AiContextIds.Count, selected = state.SelectedItemIds.Count;
        contextText.Text = sent > 0 ? Tr($"보낸 카드 {sent}개 포함", $"{sent} sent cards included")
            : selected > 0 ? Tr($"선택 카드 {selected}개 포함", $"{selected} selected cards included")
            : Tr("보드 전체", "Whole board");
        contextClear.Visibility = sent > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateAiSend()
    {
        bool stop = running || starting;
        PaintSend(aiSend, stop ? G.Stop : G.Send, stop ? Tr("중지", "Stop") : Tr("전송", "Send"), stop);
        aiSend.Opacity = stop || aiBox.Text.Trim().Length > 0 ? 1 : 0.5;
    }

    private void OnAiTextChanged(object sender, TextChangedEventArgs e)
    {
        aiHint.Visibility = aiBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateAiSend();
    }

    /// Enter sends, Shift+Enter starts a new line.
    private void OnAiKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || (Keyboard.Modifiers & ModifierKeys.Shift) != 0) return;
        e.Handled = true;
        if (!running && !starting) SendAi();
    }

    private void OnAiSendClicked()
    {
        if (running || starting) StopAi();
        else SendAi();
    }

    /// A turn started with the prompt and the cards sent to the AI (the selected ones when none were); the sent ones
    /// are let go with it, and pinned again when the turn could not start. Starting writes the task card and the
    /// prompt to disk and may start the board MCP, so it runs off the UI thread; what follows comes back through the
    /// AI's events.
    private void SendAi()
    {
        string prompt = aiBox.Text.Trim();
        if (prompt.Length == 0 || running || starting) return;
        EnsureLoaded(ai);
        bool pinned = state.AiContextIds.Count > 0;
        var sources = pinned ? state.AiContextIds.ToList() : state.SelectedItemIds.ToList();
        var manager = state.Manager;
        string board = boardId;
        aiBox.Clear();
        state.ClearAiContext();
        starting = true;
        UpdateAiSend();
        UpdateStatus();
        _ = Task.Run(() =>
        {
            try
            {
                manager.Ai.Start(board, prompt, sources);
            }
            catch (Exception e) when (e is InvalidOperationException or ArgumentException or IOException or UnauthorizedAccessException or KeyNotFoundException)
            {
                Log.Error("board ai start", e);
                Post(() =>
                {
                    starting = false;
                    running = manager.Ai.ActiveOn(board) is not null;
                    if (aiBox.Text.Length == 0) aiBox.Text = prompt; // the prompt is not lost with the turn
                    if (pinned && state.AiContextIds.Count == 0) state.SetAiContext(sources); // nor the cards sent with it
                    Note(ai, running
                        ? Tr("이전 AI 작업이 아직 진행 중입니다. 끝난 뒤에 다시 요청할 수 있습니다.", "The previous AI task is still running. Please ask again when it ends.")
                        : Tr("AI 작업을 시작하지 못했습니다. 잠시 후 다시 시도가 필요합니다.", "Could not start the AI task. Please try again in a moment."));
                    UpdateAiSend();
                    UpdateStatus();
                });
            }
        });
    }

    private void StopAi()
    {
        if (state.Manager.Ai.ActiveOn(boardId) is { } run) state.Manager.Ai.Stop(run.RunId);
    }

    private void OnTeamTextChanged(object sender, TextChangedEventArgs e)
    {
        teamHint.Visibility = teamBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateMention();
    }

    private void OnTeamKey(object sender, KeyEventArgs e)
    {
        if (mentionCard.Visibility == Visibility.Visible && mentionMatches.Count > 0)
        {
            switch (e.Key)
            {
                case Key.Down:
                    mentionIndex = (mentionIndex + 1) % mentionMatches.Count;
                    FillMention();
                    e.Handled = true;
                    return;
                case Key.Up:
                    mentionIndex = (mentionIndex + mentionMatches.Count - 1) % mentionMatches.Count;
                    FillMention();
                    e.Handled = true;
                    return;
                case Key.Enter:
                case Key.Tab:
                    ChooseMention(mentionMatches[mentionIndex]);
                    e.Handled = true;
                    return;
                case Key.Escape:
                    mentionDismissed = true;
                    HideMention();
                    e.Handled = true;
                    return;
            }
        }
        if (e.Key != Key.Enter || (Keyboard.Modifiers & ModifierKeys.Shift) != 0) return;
        e.Handled = true;
        SendTeam();
    }

    private void OnTeamSendClicked() => SendTeam();

    private void SendTeam()
    {
        string text = teamBox.Text.Trim();
        if (text.Length == 0) return;
        EnsureLoaded(team);
        // the mention goes along only while the message still names the card it was picked for
        string? mention = mentionItemId is not null && mentionLabel is not null
            && text.Contains("@" + mentionLabel, StringComparison.Ordinal) && state.FindLiveItem(mentionItemId) is not null
            ? mentionItemId
            : null;
        try
        {
            state.Manager.PostChat(boardId, text, state.LocalNick, mention);
        }
        catch (Exception e) when (e is ArgumentException or IOException or UnauthorizedAccessException or KeyNotFoundException or ObjectDisposedException)
        {
            Log.Error("board chat post", e);
            Note(team, Tr("메시지를 보내지 못했습니다. 다시 시도가 필요합니다.", "Could not send the message. Please try again."));
            return;
        }
        teamBox.Clear();
        mentionItemId = null;
        mentionLabel = null;
        HideMention();
    }

    // ── @card ───────────────────────────────────────────────────────────────────────────────────

    private void OnAtClicked(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        string text = teamBox.Text;
        int caret = Math.Clamp(teamBox.CaretIndex, 0, text.Length);
        string insert = caret > 0 && !char.IsWhiteSpace(text[caret - 1]) ? " @" : "@";
        mentionDismissed = false;
        teamBox.Text = text[..caret] + insert + text[caret..];
        teamBox.CaretIndex = caret + insert.Length;
        teamBox.Focus();
        Keyboard.Focus(teamBox);
        UpdateMention();
    }

    /// The @ being typed: where it starts and what follows it up to the caret; null when the caret is not in one.
    private (int start, string query)? MentionToken()
    {
        string text = teamBox.Text;
        int caret = Math.Clamp(teamBox.CaretIndex, 0, text.Length);
        if (caret == 0) return null;
        int at = text.LastIndexOf('@', caret - 1);
        if (at < 0 || (at > 0 && !char.IsWhiteSpace(text[at - 1]))) return null;
        string query = text[(at + 1)..caret];
        if (query.Length > MaxMentionQuery || query.Contains('\n') || query.Contains('\r')) return null;
        return (at, query);
    }

    /// The list of cards over the team composer while an @ is being typed: the live cards whose name or kind holds
    /// what follows the @, the last changed first.
    private void UpdateMention()
    {
        if (MentionToken() is not { } token)
        {
            mentionDismissed = false;
            HideMention();
            return;
        }
        if (mentionDismissed)
        {
            HideMention();
            return;
        }
        string query = token.query.Trim();
        var matches = state.Doc.Items
            .Where(i => i.DeletedAt is null)
            .Where(i => query.Length == 0
                || BoardPanelKit.CardLabel(i).Contains(query, StringComparison.OrdinalIgnoreCase)
                || BoardPanelKit.KindLabel(i.Kind).Contains(query, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(i => i.UpdatedAt)
            .Take(MaxMentionRows)
            .ToList();
        // a card already picked leaves "@name " behind: the list does not come back for it
        if (matches.Count == 0 || (mentionLabel is not null && token.query.StartsWith(mentionLabel, StringComparison.Ordinal)))
        {
            HideMention();
            return;
        }
        mentionStart = token.start;
        mentionMatches = matches;
        mentionIndex = Math.Clamp(mentionIndex, 0, matches.Count - 1);
        FillMention();
        mentionCard.Visibility = Visibility.Visible;
    }

    private void FillMention()
    {
        mentionList.Children.Clear();
        for (int i = 0; i < mentionMatches.Count; i++)
        {
            var card = mentionMatches[i];
            bool on = i == mentionIndex;
            var name = Theme.T(BoardPanelKit.CardLabel(card), 12.5, Theme.P.Text, on ? Theme.Medium : Theme.Regular);
            var kind = Theme.T(BoardPanelKit.KindLabel(card.Kind), 11, Theme.P.TextDim, Theme.Regular, false);
            kind.Margin = new Thickness(10, 0, 0, 0);
            var cells = new Grid();
            cells.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            cells.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            cells.Children.Add(name);
            Grid.SetColumn(kind, 1);
            cells.Children.Add(kind);
            var row = new SmoothBorder
            {
                Child = cells,
                Padding = new Thickness(9, 5, 9, 6),
                CornerRadius = Radii.Row(6),
                Background = on ? Theme.P.Selected : Brushes.Transparent,
                Cursor = Cursors.Hand,
            };
            AutomationProperties.SetName(row, BoardPanelKit.CardLabel(card));
            AutomationProperties.SetItemStatus(row, on ? Tr("선택됨", "Selected") : "");
            int index = i;
            row.MouseEnter += (_, _) =>
            {
                if (mentionIndex == index) return;
                mentionIndex = index;
                FillMention();
            };
            row.MouseLeftButtonUp += (_, e) =>
            {
                ChooseMention(card);
                e.Handled = true;
            };
            mentionList.Children.Add(row);
        }
    }

    private void ChooseMention(BoardItem card)
    {
        string label = BoardPanelKit.CardLabel(card);
        string text = teamBox.Text;
        int start = Math.Clamp(mentionStart, 0, text.Length);
        int end = Math.Clamp(teamBox.CaretIndex, start, text.Length);
        string insert = "@" + label + " ";
        mentionItemId = card.Id;
        mentionLabel = label;
        teamBox.Text = text[..start] + insert + text[end..];
        teamBox.CaretIndex = start + insert.Length;
        HideMention();
        teamBox.Focus();
        Keyboard.Focus(teamBox);
    }

    private void HideMention()
    {
        mentionCard.Visibility = Visibility.Collapsed;
        mentionMatches = [];
        mentionIndex = 0;
        mentionStart = -1;
    }

    private void PaintMentionCard()
    {
        mentionCard.Background = UiStyle.Dew ? Theme.P.Dew.Menu : BoardPanelKit.Frozen(ColorPair.Over(Theme.P.Popup.Color, Theme.P.Solid.Color));
        mentionCard.BorderBrush = Theme.P.PopupLine;
    }
}
