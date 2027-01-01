using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Board.App;
using Bloom.Board.Core;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui.Board;

/// The rows of the two conversations: who said what, what a message names or links to, and how it goes onto the board.
internal sealed partial class BoardChatPanel
{
    /// How far the pointer moves with the button down before a message is dragged: under it a press is a click.
    private const double DragThreshold = 6;

    /// Over a row that starts something new, over one that goes on, and over a row that tells what the AI did.
    private const double HeadGap = 14, NextGap = 6, NoticeGap = 9;

    private const int MaxLinkChips = 3;

    private void AddRows(BoardChatFeed feed, BoardChatMessage message, BoardChatMessage? previous)
    {
        DateTime when = TimeOf(message.CreatedAt);
        bool newDay = previous is null ? when.Date != DateTime.Now.Date : TimeOf(previous.CreatedAt).Date != when.Date;
        if (newDay) feed.Stack.Children.Add(BoardChatLook.Day(when));
        bool newMark = message.Id == feed.NewFrom;
        if (newMark) feed.Stack.Children.Add(BoardChatLook.NewMark(feed.NewCount));
        bool sameSide = previous is not null && (feed.IsAi ? AiSide(previous) == AiSide(message) : previous.AuthorId == message.AuthorId);
        bool first = newDay || newMark || !sameSide || message.CreatedAt - previous!.CreatedAt > GroupGapMs;
        feed.Stack.Children.Add(feed.IsAi ? AiRow(message, first, when) : TeamRow(message, first, when));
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

    private static TextBlock EmptyState(BoardChatFeed feed)
    {
        var words = BoardChatLook.Aside(feed.IsAi
            ? Tr("보드에 필요한 작업을 AI에게 요청합니다. 선택한 카드는 요청과 함께 전달됩니다.", "Ask the AI for work on this board. The cards you selected go along with the request.")
            : Tr("아직 대화가 없습니다. 보드를 공유하면 참가자와 여기에서 이야기합니다.", "No messages yet. Once the board is shared, you talk with the people on it here."));
        words.Margin = new Thickness(14, 0, 14, 14);
        return words;
    }

    // ── onto the board ──────────────────────────────────────────────────────────────────────────

    /// What was said can go onto the board: dragged there once the pointer has moved past DragThreshold (a press that
    /// moves less stays a click for what is inside), or by the right-click menu. `details` goes first in the tooltip. A
    /// live card passes its title line here, so its controls keep their own presses and drags; what is typed in it is
    /// written before it goes.
    private void MakeDraggable(FrameworkElement handle, BoardChatDragPayload payload, string? details = null)
    {
        Point? pressed = null;
        string drag = Tr("보드로 드래그하여 붙이기", "Drag onto the board to attach");
        handle.ToolTip = details is null ? drag : details + Environment.NewLine + drag;
        ToolTipService.SetInitialShowDelay(handle, 800);
        handle.PreviewMouseLeftButtonDown += (_, e) => pressed = e.GetPosition(handle);
        handle.PreviewMouseLeftButtonUp += (_, _) => pressed = null;
        handle.PreviewMouseMove += (_, e) =>
        {
            if (pressed is not { } from) return;
            if (e.LeftButton != MouseButtonState.Pressed)
            {
                pressed = null;
                return;
            }
            if ((e.GetPosition(handle) - from).Length <= DragThreshold) return;
            pressed = null;
            e.Handled = true;
            if (payload.SurfaceId is { } surfaceId) FlushSurface(surfaceId);
            try
            {
                DragDrop.DoDragDrop(handle, new DataObject(BoardChatDragPayload.DragFormat, payload), DragDropEffects.Copy);
            }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException)
            {
                Log.Error("board chat drag", ex);
            }
        };
        handle.MouseRightButtonUp += (_, e) =>
        {
            var send = new ActionItem { Title = Tr("보드로 보내기", "Send to board"), Glyph = G.NewWindow, Run = () => SendToBoard(payload) };
            menu.Open(payload.SurfaceId is null
                ? [send, new ActionItem { Title = Tr("복사", "Copy"), Glyph = G.Copy, Run = () => Launch.Copy(payload.Text) }]
                : [send]);
            e.Handled = true;
        };
    }

    /// 보드로 보내기: the message becomes a card beside the one it names, else near the middle of the part of the board in
    /// sight; a live card moves to a free place there.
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
            Point at = BoardPanelKit.SendTarget(state, sendCount++, payload.MentionItemId);
            state.DropChatMessageAt(payload, at.X, at.Y);
        }
        catch (Exception e) when (e is ObjectDisposedException or KeyNotFoundException or IOException or UnauthorizedAccessException)
        {
            Log.Error("board chat send", e);
            Note(Current, Tr("보드로 보내지 못했습니다. 다시 시도하세요.", "Could not send it to the board. Please try again."));
        }
    }

    /// `content` with its 보드로 보내기 button, there while the pointer is on the row: over the content's top right corner,
    /// or left of the user's own words.
    private Grid Sendable(FrameworkElement content, BoardChatDragPayload payload, bool mine, double top = -8, double right = 0)
    {
        var send = BoardPanelKit.IconButton(G.NewWindow, Tr("보드로 보내기", "Send to board"), () => SendToBoard(payload), size: 26, glyphSize: 12, ink: Theme.P.Text);
        var plate = new SmoothBorder
        {
            Role = () => Radii.Control(28),
            Child = send,
            Background = Theme.P.Menu,
            BorderBrush = Theme.P.CardLine,
            BorderThickness = new Thickness(1),
            VerticalAlignment = mine ? VerticalAlignment.Center : VerticalAlignment.Top,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = mine ? new Thickness(0, 0, 6, 0) : new Thickness(0, top, right, 0),
            Opacity = 0,
        };
        var row = new Grid { Background = Brushes.Transparent };
        if (mine)
        {
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(content, 1);
        }
        row.Children.Add(content);
        row.Children.Add(plate);
        row.MouseEnter += (_, _) => ShowButton();
        row.MouseLeave += (_, _) => ShowButton();
        send.IsKeyboardFocusWithinChanged += (_, _) => ShowButton();
        return row;

        void ShowButton() => plate.Opacity = row.IsMouseOver || send.IsKeyboardFocusWithin ? 1 : 0;
    }

    // ── the AI's conversation ───────────────────────────────────────────────────────────────────

    private StackPanel AiRow(BoardChatMessage message, bool first, DateTime when)
    {
        var panel = new StackPanel { Margin = new Thickness(0, first ? HeadGap : NextGap, 0, 0) };
        if (!AiSide(message))
        {
            var prompt = BoardChatLook.Mine(BoardChatLook.Words(message.Text), mineWidth);
            prompt.ToolTip = BoardChatLook.Clock(when);
            panel.Children.Add(prompt);
            return panel;
        }

        if (first) panel.Children.Add(BoardChatLook.AiName(when));

        if (message.AuthorId == BoardAiCoordinator.UndoAuthorId)
        {
            if (!first) panel.Margin = new Thickness(0, NoticeGap, 0, 0);
            panel.Children.Add(BatchNotice(message));
            return panel;
        }

        if (BoardUiChatStore.SurfaceIdOf(message) is { } surfaceId)
        {
            panel.Children.Add(SurfaceSlot(surfaceId));
            return panel;
        }

        var links = LinksIn(message.Text);
        var payload = new BoardChatDragPayload(message.Id, "AI", message.Text, FromAi: true, SourceUrl: links.Count > 0 ? links[0].AbsoluteUri : null);
        // no Markdown is drawn here: its marks come off, while a drag or a copy takes the text as written
        var words = BoardChatLook.Plain(BoardChatLook.Words(MarkdownText.Plain(message.Text, keepLists: true)));
        MakeDraggable(words, payload, BoardChatLook.Clock(when));
        panel.Children.Add(Sendable(words, payload, mine: false));
        if (links.Count > 0)
        {
            var chips = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            foreach (var link in links) chips.Children.Add(SourceChip(link));
            panel.Children.Add(chips);
        }
        return panel;
    }

    /// The notice of a batch the AI applied: it can be taken back while nothing came over it, and 카드로 이동 leads to the
    /// live card it placed.
    private StackPanel BatchNotice(BoardChatMessage message)
    {
        var actions = new List<FrameworkElement>();
        if (BoardAiCoordinator.BatchIdOf(message) is { } batch && state.Manager.CanUndoAiBatch(boardId, batch))
            actions.Add(BoardChatLook.Link(Tr("되돌리기", "Undo"), Tr("AI 작업 실행 취소", "Undo AI work"), () => UndoBatch(batch)));
        string? placed = PlacedCard(message);
        if (placed is not null) actions.Add(GoToCard(placed));
        return BoardChatLook.Notice(placed is null ? G.Board : G.Sliders, message.Text, actions);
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
            Note(ai, Tr("AI 작업을 되돌리지 못했습니다. 다시 시도하세요.", "Could not undo the AI work. Please try again."));
            return;
        }
        Render(ai, keepPlace: true); // the notice loses its actions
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
        var icon = Theme.Glyph(G.Link, 11, Theme.P.TextDim);
        icon.Margin = new Thickness(0, 0, 6, 0);
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(icon);
        row.Children.Add(Theme.T(link.Host, TextSize.Aside, Theme.P.Text));
        var chip = BoardPanelKit.Chip(row, () => BoardPanelKit.OpenLink(link));
        chip.Margin = new Thickness(0, 0, 6, 6);
        chip.MaxWidth = roomWidth;
        chip.ToolTip = link.AbsoluteUri;
        AutomationProperties.SetName(chip, Tr($"출처 열기 ({link.Host})", $"Open source: {link.Host}"));
        return chip;
    }

    // ── the team's conversation ─────────────────────────────────────────────────────────────────

    private FrameworkElement TeamRow(BoardChatMessage message, bool first, DateTime when)
    {
        bool mine = message.AuthorId == state.Manager.ActorId;
        string role = RoleLabel(message.Role);
        var payload = new BoardChatDragPayload(message.Id, message.AuthorNick, message.Text, FromAi: false, MentionItemId: message.MentionItemId);
        var (text, card) = Named(message);
        var body = new StackPanel();
        if (first && !mine) body.Children.Add(BoardChatLook.PersonName(message.AuthorNick, role, when));
        if (text.Length > 0)
        {
            FrameworkElement words = mine ? BoardChatLook.Mine(BoardChatLook.Words(text), mineWidth) : BoardChatLook.Plain(BoardChatLook.Words(text));
            MakeDraggable(words, payload, mine ? $"{message.AuthorNick}, {role}, {BoardChatLook.Clock(when)}" : BoardChatLook.Clock(when));
            body.Children.Add(Sendable(words, payload, mine));
        }
        if (card is not null)
        {
            card.Margin = new Thickness(0, text.Length > 0 ? 6 : 2, 0, 0);
            card.HorizontalAlignment = mine ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            body.Children.Add(card);
        }
        var gap = new Thickness(0, first ? HeadGap : NextGap, 0, 0);
        if (mine)
        {
            body.Margin = gap;
            return body;
        }

        var row = new Grid { Margin = gap };
        if (first)
        {
            var avatar = BoardAvatar.Of(message.AuthorNick);
            avatar.HorizontalAlignment = HorizontalAlignment.Left;
            avatar.Margin = new Thickness(0, 1, 0, 0);
            row.Children.Add(avatar);
        }
        body.Margin = new Thickness(BoardChatLook.PersonIndent, 0, 0, 0);
        row.Children.Add(body);
        return row;
    }

    private static string RoleLabel(string role) => role switch
    {
        "host" => Tr("호스트", "Host"),
        "edit" => Tr("편집", "Editor"),
        _ => Tr("보기", "Viewer"),
    };

    /// A message's words and the card it names, which stands under them to be pressed. Its @name goes from the words when
    /// it stands at their start or end, so the card is not named twice.
    private (string Text, FrameworkElement? Card) Named(BoardChatMessage message)
    {
        string text = message.Text;
        if (message.MentionItemId is not { Length: > 0 } mentioned) return (text, null);
        if (state.FindLiveItem(mentioned) is not { } item)
            return (text, BoardPanelKit.Chip(Theme.T(Tr("삭제된 카드", "Deleted card"), 13, Theme.P.TextDim), null));
        string token = "@" + BoardPanelKit.CardLabel(item);
        if (text.EndsWith(token, StringComparison.Ordinal)) text = text[..^token.Length].TrimEnd();
        else if (text.StartsWith(token, StringComparison.Ordinal)) text = text[token.Length..].TrimStart();
        return (text, NamedCard(item));
    }

    /// The card a message names, small: a press brings it into sight.
    private SmoothBorder NamedCard(BoardItem item)
    {
        const double Side = 26, Tall = 36;
        var line = BoardOutlineLine.Card(item);
        var mark = BoardCardMark.Of(line, state.BoardDir, pictures, Side, Side, 6);
        mark.Margin = new Thickness(0, 0, 9, 0);
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(mark);
        row.Children.Add(Theme.T(line.Title, 13, Theme.P.Text));
        string id = item.Id;
        var chip = BoardPanelKit.Chip(row, () => state.RequestFocusItem(id), Tall);
        chip.Padding = new Thickness(5, 0, 14, 0);
        chip.MaxWidth = roomWidth - BoardChatLook.PersonIndent;
        chip.ToolTip = Tr("카드로 이동", "Go to the card");
        AutomationProperties.SetName(chip, Tr($"{line.Title} 카드로 이동", $"Go to the card {line.Title}"));
        return chip;
    }
}
