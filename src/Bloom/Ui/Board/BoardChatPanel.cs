using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Bloom.App;
using Bloom.Board.App;
using Bloom.Board.Core;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui.Board;

/// The board's chat in the window's right column (BoardChatColumn): AI | 팀원. AI is the board AI's stream: the prompts,
/// its answers and a notice per batch it made, which can be taken back there; the tool it is calling is in the status tip.
/// 팀원 is the chat kept with a shared board, with @card mentions. What is said can go onto the board, by its 보드로 보내기
/// button (to the middle of what is in sight) or dragged there (BoardChatDragPayload). The rows are drawn in
/// BoardChatPanel.Rows.cs, the live cards among them in BoardChatPanel.Surfaces.cs, a turn as it writes in
/// BoardChatPanel.Streaming.cs, the two fields in BoardChatPanel.Fields.cs. BoardManager and its AI raise their events on
/// whatever thread did the work, so every handler here only posts to the dispatcher.
internal sealed partial class BoardChatPanel : Border, IDisposable
{
    /// Messages drawn at once; older ones come in by this many more on 이전 대화 더 보기.
    private const int PageSize = 120;

    /// The user's own words take at most this share of the room across, and never less than the room in the narrowest
    /// column.
    private const double MineShare = 0.8, LeastMine = 222;

    /// Messages of one author closer together than this share a header.
    private const long GroupGapMs = 5 * 60 * 1000;

    private readonly BoardUiState state;
    private readonly string boardId;
    private readonly BoardChatFeed ai, team = new(BoardChatTab.Team);
    private readonly BoardChatHead head;
    private readonly TextBlock confirmText;
    private readonly SmoothBorder confirmBar, keepChat;
    private readonly PopupMenu menu = new();
    private BoardChatFeed? clearing;
    private string? lastTool;
    private int sendCount;
    private double columnWidth, mineWidth = LeastMine, roomWidth = MinSurfaceWidth;
    private bool active, running, starting;
    private volatile bool disposed, stopStarting;

    /// `pictures`: the window's decoded pictures, for the live cards in the AI's answers and the cards a message names.
    public BoardChatPanel(BoardUiState state, BoardLodCache? pictures = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        this.state = state;
        this.pictures = pictures;
        boardId = state.BoardId;
        ai = new BoardChatFeed(BoardChatTab.Ai, draftRows);
        running = state.Manager.Ai.ActiveOn(boardId) is not null;

        head = new BoardChatHead(state.ChatTab, tab => state.SetChatOpen(true, tab), OpenMore, () => state.SetChatOpen(false));

        // 대화 비우기 asks once more, in place
        confirmText = BoardPanelKit.Wrapped("", 14, Theme.P.Text);
        keepChat = BoardPanelKit.TextButton(Tr("취소", "Cancel"), HideConfirm, tone: ButtonTone.Accent);
        var confirmButtons = ActionButton.Line(BoardPanelKit.TextButton(Tr("비우기", "Clear"), ConfirmClear, tone: ButtonTone.Danger), keepChat);
        confirmButtons.Margin = new Thickness(0, 12, 0, 0);
        var confirmBody = new StackPanel();
        confirmBody.Children.Add(confirmText);
        confirmBody.Children.Add(confirmButtons);
        confirmBar = new SmoothBorder
        {
            Role = () => Radii.Raised,
            Child = confirmBody,
            Background = Theme.P.SegWell, // the field's, on which a plain button is seen
            Padding = new Thickness(14, 12, 14, 12),
            Margin = new Thickness(12, 0, 12, 8),
            Visibility = Visibility.Collapsed,
        };

        context = new BoardChatContext(state, pictures);
        aiField = new BoardChatComposer(Tr("AI에게 요청하기", "Ask the AI"), MaxMessageLength, OnAiSendClicked, context);
        aiField.Box.PreviewKeyDown += OnAiKey;
        var at = MentionButton();
        teamField = new BoardChatComposer(Tr("메시지 보내기", "Send a message"), MaxMessageLength, SendTeam, null, at);
        teamField.Box.PreviewKeyDown += OnTeamKey;
        teamField.Box.TextChanged += OnTeamTextChanged;
        teamField.SizeChanged += (_, e) =>
        {
            if (e.WidthChanged && mentions is { IsOpen: true }) HideMention();
        };

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.Children.Add(head);
        Put(root, confirmBar, 1);
        Put(root, ai.Scroll, 2);
        Put(root, team.Scroll, 2);
        Put(root, aiField, 3);
        Put(root, teamField, 3);
        Child = root;
        PreviewKeyDown += (_, e) =>
        {
            if (menu.HandleKey(e.Key)) e.Handled = true;
            else if (e.Key == Key.Escape && clearing is not null)
            {
                HideConfirm();
                e.Handled = true;
            }
            else if (Hotkeys.Pressed(e) == Key.OemPeriod && Keyboard.Modifiers == ModifierKeys.Control && Current.IsAi && (running || starting))
            {
                StopAi();
                e.Handled = true;
            }
        };

        state.SelectionChanged += OnContextChanged;
        state.AiContextChanged += OnContextChanged;
        state.AiBoxFocusRequested += OnAiBoxFocusRequested;
        state.SnapshotChanged += OnBoardChanged;
        state.Manager.ChatAppended += OnTeamAppended;
        state.Manager.ShareStatusChanged += OnShareStatus;
        state.Manager.SharePeersChanged += OnSharePeers;
        state.Manager.Ai.MessageAppended += OnAiMessage;
        state.Manager.Ai.ToolUsed += OnAiTool;
        state.Manager.Ai.UndoAvailable += OnAiUndo;
        state.Manager.Ai.RunChanged += OnAiRun;
        state.Manager.Ai.DraftChanged += OnAiDraft;
        state.Manager.UiChat.Changed += OnUiChatChanged;
        state.Manager.UiEvents.StateChanged += OnUiActionState;

        TakeDraft();
        SyncAiField();
        SyncTab();
    }

    private BoardChatFeed Current => state.ChatTab == BoardChatTab.Ai ? ai : team;

    /// Shown or not. A hidden chat reads no history and counts what arrives as unread.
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

    /// The column is `width` wide now: the user's words may be as wide as their share of it and a live card takes the
    /// row, so the loaded conversations are drawn again when that moved.
    public void SetWidth(double width)
    {
        if (disposed) return;
        columnWidth = width;
        if (!FitRows()) return;
        if (ai.Loaded) Render(ai, keepPlace: true);
        if (team.Loaded) Render(team, keepPlace: true);
    }

    /// The room the rows have in the column. True when it is another than before.
    private bool FitRows()
    {
        if (columnWidth <= 0) return false;
        double room = BoardChatFeed.Fit(columnWidth, MinSurfaceWidth);
        if (Math.Abs(room - roomWidth) < 1) return false;
        roomWidth = room;
        mineWidth = Math.Max(LeastMine, Math.Round(room * MineShare));
        return true;
    }

    /// The theme or the style changed: everything drawn again in it.
    public void Repaint()
    {
        if (disposed) return;
        RestyleSurfaces();
        RestyleDrafts();
        if (ai.Loaded) Render(ai, keepPlace: true);
        if (team.Loaded) Render(team, keepPlace: true);
        HideMention();
        context.Repaint();
        SyncHead();
    }

    public void Dispose()
    {
        if (disposed) return;
        DisposeSurfaces(); // first: what is typed in them is written while the chat still stands
        KeepDraft();
        ClearDrafts();
        disposed = true;
        state.SelectionChanged -= OnContextChanged;
        state.AiContextChanged -= OnContextChanged;
        state.AiBoxFocusRequested -= OnAiBoxFocusRequested;
        state.SnapshotChanged -= OnBoardChanged;
        state.Manager.ChatAppended -= OnTeamAppended;
        state.Manager.ShareStatusChanged -= OnShareStatus;
        state.Manager.SharePeersChanged -= OnSharePeers;
        state.Manager.Ai.MessageAppended -= OnAiMessage;
        state.Manager.Ai.ToolUsed -= OnAiTool;
        state.Manager.Ai.UndoAvailable -= OnAiUndo;
        state.Manager.Ai.RunChanged -= OnAiRun;
        state.Manager.Ai.DraftChanged -= OnAiDraft;
        state.Manager.UiChat.Changed -= OnUiChatChanged;
        state.Manager.UiEvents.StateChanged -= OnUiActionState;
        HideMention();
        menu.Close();
    }

    private static void Put(Grid root, UIElement part, int row)
    {
        Grid.SetRow(part, row);
        root.Children.Add(part);
    }

    // ── from the manager's threads to this one ──────────────────────────────────────────────────

    /// `action` on the UI thread, unless the chat is gone by then.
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
        if (e.BoardId == boardId) Post(SyncHead);
    }

    private void OnSharePeers(BoardSharePeers e)
    {
        if (e.BoardId == boardId) Post(SyncHead);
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
            SyncHead();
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
            var current = state.Manager.Ai.ActiveOn(boardId);
            if (current is not null && current.RunId != e.RunId) return;
            running = current is not null;
            if (e.State == BoardAiRunState.Running || running) starting = false;
            if (!running) lastTool = null;
            if (e.State == BoardAiRunState.Failed) Note(ai, e.Error ?? Tr("AI 작업을 마치지 못했습니다.", "The AI task could not finish."));
            else if (e.State == BoardAiRunState.Stopped) Note(ai, Tr("AI 작업을 중지했습니다.", "The AI task was stopped."));
            SyncAiField();
            SyncHead();
            SyncSurfaceAgents();
        });
    }

    // ── which conversation, and how it stands ───────────────────────────────────────────────────

    private void SyncTab()
    {
        if (disposed) return;
        bool aiTab = state.ChatTab == BoardChatTab.Ai;
        head.Set(state.ChatTab);
        ai.Scroll.Visibility = aiField.Visibility = aiTab ? Visibility.Visible : Visibility.Collapsed;
        team.Scroll.Visibility = teamField.Visibility = aiTab ? Visibility.Collapsed : Visibility.Visible;
        if (clearing is not null && clearing != Current) HideConfirm();
        if (aiTab) HideMention();

        var shown = active ? Current : null;
        foreach (var feed in new[] { ai, team })
            if (feed != shown && feed.Seen() && feed.Loaded) Render(feed, keepPlace: false);
        if (shown is not null)
        {
            bool news = shown.Open();
            if (!shown.Loaded) Load(shown);
            else if (news) Render(shown, keepPlace: false);
            state.SetUnread(shown.Tab, 0);
        }
        SyncDrafts();
        SyncHead();
    }

    /// The AI's: that a turn runs and the tool it calls, nothing else. The team's: who is here, else whether the board is
    /// shared.
    private void SyncHead()
    {
        if (disposed) return;
        if (state.ChatTab == BoardChatTab.Ai)
        {
            if (running || starting) head.Work(lastTool);
            else head.Rest();
        }
        else if (state.Manager.GetShare(boardId) is { } share)
        {
            var here = share.Peers.Where(p => p.State == Bloom.Board.Host.AdmissionState.Approved).Select(p => p.Nick).ToList();
            if (here.Count > 0) head.ShowPeople([.. here, state.LocalNick]);
            else head.Say(Tr("공유 중", "Sharing"), Theme.P.Accent);
        }
        else head.Say(Tr("공유 꺼짐", "Not shared"), Theme.P.TextFaint);
        head.ShowMore(CanClear(Current));
    }

    // ── 대화 비우기 ─────────────────────────────────────────────────────────────────────────────

    /// A conversation can be emptied while nothing is writing to it: the AI's while no turn runs, the team's while
    /// the board is not shared (the guests would keep theirs).
    private bool CanClear(BoardChatFeed feed) =>
        feed.Loaded && feed.All.Count > 0 && (feed.IsAi ? !running && !starting : !state.Manager.IsShared(boardId));

    private void OpenMore(FrameworkElement under)
    {
        var feed = Current;
        if (!CanClear(feed)) return;
        under.Focus();
        menu.Open([new ActionItem { Title = Tr("대화 비우기", "Clear conversation"), Glyph = G.Delete, Danger = true, Run = () => AskClear(feed) }], under);
    }

    /// QA: 대화 비우기 picked for the conversation shown.
    internal void AskClearForQa() => AskClear(Current);

    private void AskClear(BoardChatFeed feed)
    {
        if (disposed || !CanClear(feed)) return;
        clearing = feed;
        confirmText.Text = Hangul.KeepAll(feed.IsAi
            ? Tr("AI 대화 기록을 모두 삭제합니다. 되돌릴 수 없습니다.", "This deletes the whole AI conversation. It cannot be undone.")
            : Tr("팀원 대화 기록을 모두 삭제합니다. 되돌릴 수 없습니다.", "This deletes the whole team conversation. It cannot be undone."));
        confirmBar.Visibility = Visibility.Visible;
        keepChat.Focus(); // what Enter takes
    }

    private void HideConfirm()
    {
        clearing = null;
        bool answered = confirmBar.IsKeyboardFocusWithin;
        confirmBar.Visibility = Visibility.Collapsed;
        if (answered) (Current.IsAi ? aiField : teamField).Box.Focus();
    }

    private void ConfirmClear()
    {
        var feed = clearing;
        HideConfirm();
        if (feed is null || !CanClear(feed)) return;
        try
        {
            BoardChatLog.Clear(feed.IsAi ? Path.Combine(state.BoardDir, BoardAiCoordinator.AiChatFolder) : state.BoardDir);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Error("board chat clear", e);
            Note(feed, Tr("대화 기록을 삭제하지 못했습니다. 다시 시도하세요.", "Could not clear the conversation. Please try again."));
            return;
        }
        if (feed.IsAi) DisposeSurfaces(); // their lines are gone
        feed.Clear();
        Render(feed, keepPlace: false);
        SyncHead();
    }

    // ── the conversations ───────────────────────────────────────────────────────────────────────

    private void Load(BoardChatFeed feed)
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

    /// A message that just arrived: drawn at the end of its conversation when that is loaded (one not opened yet reads it
    /// from the log when it is), counted as unread while it is not the one looked at.
    private void Accept(BoardChatFeed feed, BoardChatMessage message)
    {
        if (IsToolBadge(message)) return;
        bool mine = message.AuthorId == state.Manager.ActorId;
        bool looking = active && Current == feed;
        if (feed.Loaded)
        {
            if (!feed.Ids.Add(message.Id)) return;
            bool stick = mine || NearEnd(feed);
            var previous = feed.All.Count > 0 ? feed.All[^1] : null;
            feed.All.Add(message);
            bool answered = mine && feed.Seen();
            if (previous is null || answered) Render(feed, keepPlace: false); // the empty state goes, or the 새 메시지 line
            else AddRows(feed, message, previous);
            if (feed.IsAi) AfterAiMessage(message);
            if (stick) ScrollToEnd(feed);
        }
        if (!looking && !mine)
        {
            feed.Miss(message.Id);
            state.SetUnread(feed.Tab, feed.Unread);
        }
        SyncHead();
    }

    /// A tool the AI called, as a board's AI log may still hold it from before: not shown, not counted (the head names
    /// the tool in its tooltip while the turn runs).
    private static bool IsToolBadge(BoardChatMessage message) => message.AuthorId == BoardAiCoordinator.ToolAuthorId;

    private static bool NearEnd(BoardChatFeed feed) => feed.Scroll.VerticalOffset >= feed.Scroll.ScrollableHeight - 48;

    private void ScrollToEnd(BoardChatFeed feed) => Dispatcher.BeginInvoke(new Action(feed.Scroll.ScrollToEnd), DispatcherPriority.Loaded);

    private void Render(BoardChatFeed feed, bool keepPlace)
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

    private SmoothBorder OlderButton(BoardChatFeed feed)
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
        button.Margin = new Thickness(0, 10, 0, 0);
        return button;
    }

    /// A line at the conversation's end that is not part of it (a turn that failed, a send that did not go).
    private void Note(BoardChatFeed feed, string text)
    {
        if (disposed || !feed.Loaded) return;
        var words = BoardChatLook.Aside(text);
        words.Margin = new Thickness(0, 14, 0, 0);
        AutomationProperties.SetLiveSetting(words, AutomationLiveSetting.Polite);
        if (feed.All.Count == 0) feed.Stack.Children.Clear();
        feed.Stack.Children.Add(words);
        ScrollToEnd(feed);
    }

    // ── what goes along ─────────────────────────────────────────────────────────────────────────

    private void OnContextChanged()
    {
        if (!disposed) context.Sync();
    }

    /// AI에게 보내기 opened the chat: the caret goes to the prompt box once the window is laid out and shown.
    private void OnAiBoxFocusRequested() => Dispatcher.BeginInvoke(new Action(() =>
    {
        if (!disposed && aiField.Box.IsVisible) aiField.Box.Focus();
    }), DispatcherPriority.Loaded);
}
