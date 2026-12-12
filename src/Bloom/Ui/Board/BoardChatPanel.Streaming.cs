using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Shapes;
using Bloom.Board.App;
using Bloom.Board.Core;
using Bloom.Core;

namespace Bloom.Ui.Board;

/// The AI tab while a turn writes: the reply so far as a growing bubble and the chat cards it is writing as drafts
/// (BoardAiCoordinator.DraftOf), each replaced by the real message or card when it lands. A card the turn puts on the
/// board is the board's draft layer's, and a rewrite of a card (a draft with a SurfaceId) is never previewed. The rows
/// stay at the feed's end below the stored messages. Nothing is read or drawn while the AI tab is not in sight; opening
/// it draws what was written meanwhile at once. A draft card's view becomes its card's view when the card lands
/// (TakeDraftView), so the bubble turns into the card in place.
internal sealed partial class BoardChatPanel
{
    /// The drafts are drawn at most this often (10 times a second): DraftChanged comes with every piece.
    private const int DraftGapMs = 100;

    /// The still block at the end of a reply being written; nothing here moves or ticks.
    private const double CaretWidth = 6, CaretHeight = 12;

    /// The dot before 작성 중 on a card being written.
    private const double WritingDot = 6;

    private readonly Dictionary<string, ChatDraft> chatDrafts = new(StringComparer.Ordinal); // by tool call id
    private readonly HashSet<string> landedDrafts = new(StringComparer.Ordinal); // calls whose view their card took
    private readonly StackPanel draftRows = new();
    private readonly TextBlock replyText = MessageText("");
    private readonly Run replyRun = new();
    private FrameworkElement? replyRow, draftHeader;
    private string replyDraft = "";
    private int draftOrder, draftPending, draftDraws;
    private long lastDraftDraw;
    private volatile bool draftsShown;

    /// QA: how many times the drafts were drawn, the reply bubble's words, and the view of each chat card being written.
    internal (int Draws, string Reply, IReadOnlyList<LiveCardView> Cards) DraftsForQa() =>
        (draftDraws, replyRow?.Parent == draftRows ? replyDraft : "", chatDrafts.Values.OrderBy(d => d.Order).Select(d => d.View.View).ToList());

    /// What the board's turn is writing changed (any thread): one draw scheduled, DraftGapMs after the last, none while
    /// one waits; at once when the turn ended (its drafts go).
    private void OnAiDraft(string changedBoardId)
    {
        if (changedBoardId != boardId || disposed) return;
        if (state.Manager.Ai.DraftOf(boardId) is null)
        {
            Post(DrawDrafts);
            return;
        }
        if (!draftsShown || Interlocked.Exchange(ref draftPending, 1) == 1) return;
        long wait = DraftGapMs - (long)Stopwatch.GetElapsedTime(Interlocked.Read(ref lastDraftDraw)).TotalMilliseconds;
        if (wait <= 0) Post(DrawDrafts);
        else _ = Task.Delay(TimeSpan.FromMilliseconds(wait)).ContinueWith(_ => Post(DrawDrafts), TaskScheduler.Default);
    }

    /// The chat was shown, hidden or switched tabs: drafts are read only while the AI tab is in sight.
    private void SyncDrafts()
    {
        bool shown = active && state.ChatTab == BoardChatTab.Ai;
        bool opened = shown && !draftsShown;
        draftsShown = shown;
        if (opened) DrawDrafts();
    }

    /// The reply and the chat cards as the turn has them now; all of it gone when the turn ended.
    private void DrawDrafts()
    {
        Interlocked.Exchange(ref draftPending, 0);
        Interlocked.Exchange(ref lastDraftDraw, Stopwatch.GetTimestamp());
        if (disposed) return;
        if (state.Manager.Ai.DraftOf(boardId) is not { } drafts)
        {
            ClearDrafts();
            return;
        }
        if (!draftsShown || !ai.Loaded) return;
        draftDraws++;
        bool stick = NearEnd(ai);
        var cards = drafts.Cards.Where(d => d is { Target: not BoardAiDraftTarget.Board, SurfaceId: null, Program.Length: > 0 } && !landedDrafts.Contains(d.CallId)).ToList();
        foreach (string gone in chatDrafts.Keys.Where(id => !cards.Exists(c => c.CallId == id)).ToList()) DropDraft(gone);
        foreach (var card in cards)
        {
            if (!chatDrafts.TryGetValue(card.CallId, out var draft))
            {
                draft = new ChatDraft(new LiveCardDraftView(SurfaceKit), draftOrder++);
                draft.View.View.Padding = SurfaceViewPadding;
                chatDrafts[card.CallId] = draft;
            }
            draft.View.Feed(card.Title ?? "", card.Program);
            draft.Program = card.Program;
            draft.Title.Text = TitleOf(draft.View.Title);
        }
        replyDraft = drafts.Text;
        LayoutDrafts(rebuild: false);
        if (stick) ScrollToEnd(ai);
    }

    /// A message landed in the AI feed: the reply bubble gives way to the stored reply (the same words), and the rows
    /// go back below it.
    private void AfterAiMessage(BoardChatMessage message)
    {
        if (message.AuthorId == BoardAiCoordinator.AiAuthorId) replyDraft = "";
        LayoutDrafts(rebuild: false);
    }

    /// The feed was drawn again (a new width, a new theme): the rows are put back at its end in today's look.
    private void RedrawDrafts()
    {
        if (chatDrafts.Count == 0 && replyDraft.Length == 0) return;
        LayoutDrafts(rebuild: true);
    }

    private void RestyleDrafts()
    {
        foreach (var draft in chatDrafts.Values) draft.View.View.Restyle();
    }

    /// The card that just landed in the chat as `surfaceId` takes the view of the draft it was written from (its
    /// program so far is the start of the stored one), and the draft's bubble goes; null when no draft matches.
    private LiveCardView? TakeDraftView(string surfaceId)
    {
        if (chatDrafts.Count == 0 || !surfaces.TryGetValue(surfaceId, out var entry) || entry.Kept?.Program is not { } program) return null;
        var (callId, draft) = chatDrafts.OrderBy(p => p.Value.Order).FirstOrDefault(p => p.Value.Program.Length > 0 && program.StartsWith(p.Value.Program, StringComparison.Ordinal));
        if (draft is null) return null;
        chatDrafts.Remove(callId);
        landedDrafts.Add(callId);
        var view = draft.View.Detach();
        if (draft.Row is { } row) draftRows.Children.Remove(row);
        draft.View.Dispose();
        return view;
    }

    private void DropDraft(string callId)
    {
        if (!chatDrafts.Remove(callId, out var draft)) return;
        if (draft.Row is { } row) draftRows.Children.Remove(row);
        draft.View.Dispose();
    }

    /// Everything the turn was writing gone at once (it stopped, failed or ended, or the pane is closing).
    private void ClearDrafts()
    {
        foreach (string callId in chatDrafts.Keys.ToList()) DropDraft(callId);
        landedDrafts.Clear();
        replyDraft = "";
        draftRows.Children.Clear();
        draftHeader = null;
    }

    /// The rows in order (the cards being written, then the reply being written, the newest thing), under the AI's
    /// header when the stored line above is not the AI's, and kept last in the feed. `rebuild`: the bubbles made anew.
    private void LayoutDrafts(bool rebuild)
    {
        var wanted = new List<FrameworkElement>();
        foreach (var draft in chatDrafts.Values.OrderBy(d => d.Order))
        {
            if (rebuild || draft.Row is null) draft.Row = DraftCardRow(draft);
            wanted.Add(draft.Row);
        }
        if (replyDraft.Length > 0)
        {
            replyRun.Text = MarkdownText.Plain(replyDraft, keepLists: true); // as the stored reply will show it
            if (rebuild || replyRow is null) replyRow = ReplyRow();
            wanted.Add(replyRow);
        }
        // as AiRow spaces its rows: 4 above a row, the header's own space above the first under a header
        bool header = wanted.Count > 0 && NeedsAiHeader();
        for (int i = 0; i < wanted.Count; i++) wanted[i].Margin = new Thickness(0, i == 0 && header ? 0 : 4, 0, 0);
        if (header)
        {
            if (rebuild || draftHeader is null) draftHeader = AiHeaderRow();
            wanted.Insert(0, draftHeader);
        }
        if (!draftRows.Children.Cast<UIElement>().SequenceEqual(wanted))
        {
            draftRows.Children.Clear();
            foreach (var row in wanted)
            {
                Detach(row);
                draftRows.Children.Add(row);
            }
        }
        KeepDraftsLast();
    }

    /// The AI's header comes with the rows as it would with a stored line: after the user's prompt, or a long pause.
    private bool NeedsAiHeader()
    {
        if (ai.All.Count == 0) return true;
        var last = ai.All[^1];
        return !AiSide(last) || DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - last.CreatedAt > GroupGapMs;
    }

    private void KeepDraftsLast()
    {
        var stack = ai.Stack;
        if (draftRows.Children.Count == 0 || ai.All.Count == 0)
        {
            if (draftRows.Parent is Panel holder) holder.Children.Remove(draftRows);
            return;
        }
        if (draftRows.Parent == stack && stack.Children[^1] == draftRows) return;
        Detach(draftRows);
        stack.Children.Add(draftRows);
    }

    private StackPanel AiHeaderRow()
    {
        var row = new StackPanel();
        var header = AiHeader(DateTime.Now);
        header.Margin = new Thickness(0, 10, 0, 5);
        row.Children.Add(header);
        return row;
    }

    /// The reply so far in the AI's bubble, a still caret after the last word.
    private StackPanel ReplyRow()
    {
        Detach(replyText);
        if (replyText.Inlines.Count == 0)
        {
            var caret = new Border
            {
                Width = CaretWidth,
                Height = CaretHeight,
                CornerRadius = new CornerRadius(1),
                Background = Theme.P.Accent,
                Margin = new Thickness(2, 0, 0, 0),
            };
            replyText.Inlines.Add(replyRun);
            replyText.Inlines.Add(new InlineUIContainer(caret) { BaselineAlignment = BaselineAlignment.Center });
        }
        else if (replyText.Inlines.LastInline is InlineUIContainer { Child: Border caret })
        {
            caret.Background = Theme.P.Accent;
        }
        replyText.Foreground = Theme.P.Text;
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left };
        row.Children.Add(Bubble(replyText, mine: false));
        return row;
    }

    /// A chat card being written: the live card's bubble (as wide, the same title line) with 작성 중 at the title's end
    /// and no 보드로 보내기 yet; its view draws the program so far, locked.
    private StackPanel DraftCardRow(ChatDraft draft)
    {
        draft.Title = Theme.T(TitleOf(draft.View.Title), 11.5, Theme.P.TextDim, Theme.Medium);
        var dot = new Ellipse { Width = WritingDot, Height = WritingDot, Fill = Theme.P.Accent, Margin = new Thickness(8, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center };
        var writing = new StackPanel { Orientation = Orientation.Horizontal };
        writing.Children.Add(dot);
        writing.Children.Add(Theme.T(Tr("작성 중", "Writing"), 11.5, Theme.P.AccentText, Theme.Medium, false));
        DockPanel.SetDock(writing, Dock.Right);
        var head = new DockPanel { LastChildFill = true };
        head.Children.Add(writing);
        head.Children.Add(draft.Title);
        Detach(draft.View);
        var body = new StackPanel();
        body.Children.Add(head);
        body.Children.Add(draft.View);
        var bubble = Bubble(body, mine: false);
        bubble.Width = surfaceWidth;
        bubble.MaxWidth = surfaceWidth;
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left };
        row.Children.Add(bubble);
        return row;
    }

    private static string TitleOf(string title) => title.Length > 0 ? title : Tr("라이브 카드", "Live card");

    /// One chat card being written: its view, the program it was last fed, its row and title once drawn.
    private sealed class ChatDraft(LiveCardDraftView view, int order)
    {
        public LiveCardDraftView View { get; } = view;

        /// When it was first drawn among the turn's cards.
        public int Order { get; } = order;

        public string Program { get; set; } = "";

        public FrameworkElement? Row { get; set; }

        public TextBlock Title { get; set; } = new();
    }
}
