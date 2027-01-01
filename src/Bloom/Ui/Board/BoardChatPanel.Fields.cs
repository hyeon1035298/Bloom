using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Board.Core;
using Bloom.Core;

namespace Bloom.Ui.Board;

/// The two fields at the chat's foot: a request to the board AI with what goes along, and a message to the team with the
/// list of cards that opens over it at an @.
internal sealed partial class BoardChatPanel
{
    private const int MaxMentionRows = 6;
    private const int MaxMentionQuery = 24;
    private const int MaxMessageLength = 4000;

    private readonly BoardChatComposer aiField, teamField;
    private readonly BoardChatContext context;
    private PickerMenu? mentions;
    private string? mentionItemId, mentionLabel;
    private int dismissedAt = -1;

    // ── what was not sent ───────────────────────────────────────────────────────────────────────

    private void KeepDraft() => BoardChatDrafts.Keep(
        boardId,
        new BoardChatDrafts.Draft(aiField.Box.Text, [.. state.AiContextIds], teamField.Box.Text, mentionItemId, mentionLabel));

    /// The fields as this board was left, the caret at their end.
    private void TakeDraft()
    {
        if (BoardChatDrafts.Of(boardId) is not { } draft) return;
        aiField.Box.Text = draft.Prompt;
        aiField.Box.CaretIndex = draft.Prompt.Length;
        state.SetAiContext(draft.SentCards);
        (mentionItemId, mentionLabel) = (draft.MentionId, draft.MentionLabel);
        teamField.Box.Text = draft.Message;
        teamField.Box.CaretIndex = draft.Message.Length;
    }

    /// QA: the two fields' boxes.
    internal (TextBox Ai, TextBox Team) BoxesForQa => (aiField.Box, teamField.Box);

    // ── to the AI ───────────────────────────────────────────────────────────────────────────────

    /// A turn was sent and has not begun yet: the AI does not count it as running so far (BoardAiCoordinator.ActiveOn).
    public bool Starting => starting;

    private void SyncAiField() => aiField.SetStops(running || starting);

    /// Enter sends, Shift+Enter starts a new line.
    private void OnAiKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || (Keyboard.Modifiers & ModifierKeys.Shift) != 0) return;
        e.Handled = true;
        if (!e.IsRepeat && !running && !starting) SendAi();
    }

    private void OnAiSendClicked()
    {
        if (running || starting) StopAi();
        else SendAi();
    }

    /// A turn started with the prompt and the cards sent to the AI (the selected ones when none were); the sent ones
    /// are let go with it, and pinned again when the turn could not start. Starting writes the task card and the
    /// prompt to disk and may start the board MCP, so it runs off the UI thread; what follows comes back through the
    /// AI's events. A chat that is gone by then has no window to show the turn in: it is not started, or stopped at once.
    private void SendAi()
    {
        var box = aiField.Box;
        string prompt = box.Text.Trim();
        if (prompt.Length == 0 || running || starting) return;
        Load(ai);
        bool pinned = state.AiContextIds.Count > 0;
        var sources = pinned ? state.AiContextIds.ToList() : state.SelectedItemIds.ToList();
        var manager = state.Manager;
        string board = boardId;
        box.Clear();
        state.ClearAiContext();
        stopStarting = false;
        starting = true;
        SyncAiField();
        SyncHead();
        _ = Task.Run(() =>
        {
            try
            {
                if (!disposed && !stopStarting)
                {
                    var run = manager.Ai.Start(board, prompt, sources);
                    if (disposed || stopStarting) manager.Ai.Stop(run.RunId);
                    return;
                }
            }
            catch (Exception e) when (e is InvalidOperationException or ArgumentException or IOException or UnauthorizedAccessException or KeyNotFoundException)
            {
                Log.Error("board ai start", e);
            }
            _ = Dispatcher.BeginInvoke(() => NotStarted(prompt, pinned ? sources : []));
        });
    }

    /// The prompt is not lost with the turn that did not start, nor the cards pinned for it: they go back into the field,
    /// or wait with what else was not sent once the chat is gone.
    private void NotStarted(string prompt, IReadOnlyList<string> cards)
    {
        if (disposed)
        {
            var left = BoardChatDrafts.Of(boardId) ?? new BoardChatDrafts.Draft("", [], "", null, null);
            if (left.Prompt.Length == 0) BoardChatDrafts.Keep(boardId, left with { Prompt = prompt, SentCards = left.SentCards.Count > 0 ? left.SentCards : cards });
            return;
        }
        starting = false;
        running = state.Manager.Ai.ActiveOn(boardId) is not null;
        if (aiField.Box.Text.Length == 0) aiField.Box.Text = prompt;
        if (cards.Count > 0 && state.AiContextIds.Count == 0) state.SetAiContext(cards);
        if (!stopStarting) Note(ai, running
            ? Tr("이전 AI 작업이 아직 진행 중입니다. 끝난 뒤에 다시 요청할 수 있습니다.", "The previous AI task is still running. Please ask again when it ends.")
            : Tr("AI 작업을 시작하지 못했습니다. 잠시 후 다시 시도하세요.", "Could not start the AI task. Please try again in a moment."));
        SyncAiField();
        SyncHead();
    }

    private void StopAi()
    {
        if (starting) stopStarting = true;
        if (state.Manager.Ai.ActiveOn(boardId) is { } run) state.Manager.Ai.Stop(run.RunId);
    }

    // ── to the team ─────────────────────────────────────────────────────────────────────────────

    private void OnTeamTextChanged(object sender, TextChangedEventArgs e) => UpdateMention();

    private void OnTeamKey(object sender, KeyEventArgs e)
    {
        // Space and the rest of the typing still belong to the box, including spaces in a card's name.
        if (mentions is { IsOpen: true } picker && e.Key is Key.Up or Key.Down or Key.Enter or Key.Tab or Key.Escape)
        {
            e.Handled = picker.HandleKey(e.Key == Key.Tab ? Key.Enter : e.Key);
            return;
        }
        if (e.Key != Key.Enter || (Keyboard.Modifiers & ModifierKeys.Shift) != 0) return;
        e.Handled = true;
        // The Enter that chose a mention may still be down.
        if (!e.IsRepeat) SendTeam();
    }

    private void SendTeam()
    {
        string text = teamField.Box.Text.Trim();
        if (text.Length == 0) return;
        Load(team);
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
            Note(team, Tr("메시지를 보내지 못했습니다. 다시 시도하세요.", "Could not send the message. Please try again."));
            return;
        }
        teamField.Box.Clear();
        mentionItemId = null;
        mentionLabel = null;
        HideMention();
    }

    // ── @card ───────────────────────────────────────────────────────────────────────────────────

    /// The @ in the team's field: it opens the list of cards as typing one does, and closes it while it is open.
    private SmoothBorder MentionButton()
    {
        const double Side = 30;
        Brush ink = Theme.P.TextDim;
        var face = Theme.Label("@", 15, ink, inBorder: true);
        face.HorizontalAlignment = HorizontalAlignment.Center;
        string name = Tr("카드 멘션", "Mention a card");
        var at = new InvokeBorder(StartMention)
        {
            Role = () => Radii.Control(Side),
            Width = Side,
            Height = Side,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(4, 0, 0, (SendKey.Side - Side) / 2),
            ToolTip = name,
            Child = face,
        };
        AutomationProperties.SetName(at, name);
        at.TakePointer(plane: true);
        at.TakeKeyboard();
        return at;
    }

    private void StartMention()
    {
        if (mentions is { IsOpen: true } picker)
        {
            picker.Close();
            return;
        }
        var box = teamField.Box;
        string text = box.Text;
        int caret = Math.Clamp(box.CaretIndex, 0, text.Length);
        string insert = caret > 0 && !char.IsWhiteSpace(text[caret - 1]) ? " @" : "@";
        dismissedAt = -1;
        box.Text = text[..caret] + insert + text[caret..];
        box.CaretIndex = caret + insert.Length;
        box.Focus();
        Keyboard.Focus(box);
        UpdateMention();
    }

    /// The @ being typed: where it starts and what follows it up to the caret; null when the caret is not in one.
    private (int start, string query)? MentionToken()
    {
        string text = teamField.Box.Text;
        int caret = Math.Clamp(teamField.Box.CaretIndex, 0, text.Length);
        if (caret == 0) return null;
        int at = text.LastIndexOf('@', caret - 1);
        if (at < 0 || (at > 0 && !char.IsWhiteSpace(text[at - 1]))) return null;
        string query = text[(at + 1)..caret];
        if (query.Length > MaxMentionQuery || query.Contains('\n') || query.Contains('\r')) return null;
        return (at, query);
    }

    /// The list of cards over the team's field while an @ is being typed: the live cards whose name or kind holds what
    /// follows the @, the last changed first.
    private void UpdateMention()
    {
        // Restoring a saved draft never opens a popup for a hidden column.
        if (!active || !teamField.IsVisible || MentionToken() is not { } token)
        {
            dismissedAt = -1;
            HideMention();
            return;
        }
        if (token.start == dismissedAt || (mentionLabel is not null && token.query.StartsWith(mentionLabel, StringComparison.Ordinal)))
        {
            HideMention();
            return;
        }
        dismissedAt = -1;
        string query = token.query.Trim();
        var matches = state.Doc.Items
            .Where(i => i.DeletedAt is null)
            .Where(i => query.Length == 0
                || (i.Image?.Caption?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false)
                || BoardPanelKit.CardLabel(i).Contains(query, StringComparison.OrdinalIgnoreCase)
                || BoardPanelKit.KindLabel(i.Kind).Contains(query, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(i => i.UpdatedAt)
            .Take(MaxMentionRows)
            .Select(i => MentionItem(i, token.start))
            .ToList();
        if (matches.Count == 0)
        {
            HideMention();
            return;
        }
        if (mentions is null)
        {
            var picker = new PickerMenu(teamField.ActualWidth);
            picker.Closed += () =>
            {
                // Esc and an outside press close the popup itself. Keep this @ quiet, not the next one.
                if (picker != mentions || picker.IsOpen) return;
                dismissedAt = MentionToken()?.start ?? -1;
                mentions = null;
            };
            mentions = picker;
        }
        mentions.Open(matches, teamField, above: true);
        mentions.HandleKey(Key.Down); // Enter or Tab can take the first match without an arrow first
    }

    private PickerItem MentionItem(BoardItem card, int start)
    {
        var line = BoardOutlineLine.Card(card);
        return new PickerItem(line.Title,
            Lead: () => BoardCardMark.Of(line, state.BoardDir, pictures),
            Tail: line.Tail.Length == 0 ? null : () => PickerSpace.Note(line.Tail),
            Run: () => ChooseMention(card, start));
    }

    private void ChooseMention(BoardItem card, int start)
    {
        if (disposed || MentionToken()?.start != start) return;
        var box = teamField.Box;
        string label = BoardPanelKit.CardLabel(card);
        string text = box.Text;
        int end = Math.Clamp(box.CaretIndex, start, text.Length);
        string insert = "@" + label + " ";
        mentionItemId = card.Id;
        mentionLabel = label;
        box.Text = text[..start] + insert + text[end..];
        box.CaretIndex = start + insert.Length;
        HideMention();
        box.Focus();
        Keyboard.Focus(box);
    }

    private void HideMention()
    {
        var picker = mentions;
        mentions = null;
        picker?.Close();
    }
}
