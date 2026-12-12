using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using Bloom.Board.App;
using Bloom.Board.Core;
using Bloom.Core;
using Bloom.Ui;
using Bloom.Ui.Board;

namespace Bloom.App;

/// `--qa-set board-ui`, second board: the board AI's live card in its chat and an external agent's waiting card. No AI
/// runs: the surface's file is saved as the board AI's board_ui with target chat saves it (BoardUiChatStore), and the
/// lines its turn writes around it go into the AI chat's log as the turn writes them. A check box pressed in the bubble
/// through its automation peer (the file's state read back), the chat at its width and at 520 (board-ui-9-chat,
/// board-ui-10-chat-520), its 보드로 보내기 pressed (the card, its surface id, the line it became;
/// board-ui-11-chat-moved), Ctrl+Z and Ctrl+Y on the move and 카드로 가기; then an external agent's card whose agent
/// button waits (board-ui-12-waiting); and the undo notice of a batch that placed that card, with 카드로 가기 while the
/// card is out of sight (board-ui-13-undo-link). A control the renderer does not draw yet is logged as missing and its
/// step skipped.
internal static partial class Captures
{
    private const string ChatSurfaceId = "shoot-checklist";
    private const double ChatWideForQa = 520;

    /// The batch whose undo notice says it placed the external agent's card.
    private const string PlacedBatchForQa = "qa-placed";

    private static async Task BoardUiChatScreens(Host host, string dir, StringBuilder log)
    {
        var manager = host.Boards;
        string boardId = manager.Create(Tr("촬영 준비", "Shoot prep")).Id;
        string imageId = Host.AddImageCard(manager, boardId, Path.Combine(dir, "ref.png"));

        // the surface's file as the board AI's board_ui with target chat saves it
        var ui = Checklist();
        manager.UiChat.Save(boardId, new BoardUiChatSurface
        {
            SurfaceId = ChatSurfaceId,
            Library = ui.Library,
            Title = ui.Title,
            Program = ui.Program,
            State = ui.State,
            CreatedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
        });
        log.AppendLine($"chat surface saved: {manager.UiChat.Find(boardId, ChatSurfaceId) is not null}");

        // the prompt, the answer and the surface's line, as the turn appends them
        string aiDir = Path.Combine(manager.BoardDir(boardId), BoardAiCoordinator.AiChatFolder);
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        BoardChatLog.Append(aiDir, new BoardChatMessage(BoardOpFactory.NewId(), manager.ActorId, Tr("나", "Me"), "host", Tr("촬영 전에 챙길 것 정리해 줘", "List what to get ready before the shoot"), null, now - 4000));
        BoardChatLog.Append(aiDir, new BoardChatMessage(BoardOpFactory.NewId(), BoardAiCoordinator.AiAuthorId, "AI", "host", Tr("다섯 가지로 정리했습니다. 체크하면서 쓰면 됩니다.", "Here are five things. Check them off as you go."), null, now - 2000));
        BoardChatLog.Append(aiDir, new BoardChatMessage(BoardAiCoordinator.UiMessagePrefix + ChatSurfaceId, BoardAiCoordinator.UiAuthorId, "AI", "host", ui.Title, null, now));
        // the notice of a batch that placed a live card on the board (its card comes later, out of sight), in the words
        // the board_ui call's notice uses
        const int placed = 1;
        BoardChatLog.Append(aiDir, new BoardChatMessage(BoardAiCoordinator.UndoMessagePrefix + PlacedBatchForQa, BoardAiCoordinator.UndoAuthorId, "AI", "host", Tr($"AI가 라이브 카드 {placed}개를 놓았습니다", $"AI placed {placed} live cards"), null, now + 1));

        if (host.OpenBoard(boardId) is not { } window)
        {
            log.AppendLine("chat board: not opened");
            return;
        }
        for (int i = 0; i < 40 && !window.IsLoaded; i++) await Task.Delay(100);
        var state = window.StateForQa;
        var surface = window.SurfaceForQa;
        var chat = window.ChatForQa;
        var panel = chat.Panel;
        var shell = new QaShell();
        panel.SurfaceKit.Shell = shell;
        window.UiCardsForQa.Kit.Shell = shell;
        double keptWidth = Settings.Current.BoardChatWidth;
        state.RefreshSnapshot();
        state.ApplyOps([Moved(state, imageId, -560, -220, 300, 200, 0, state.NextZ())]);

        // the chat on its AI tab: the prompt, the answer and the live card in its bubble
        state.SetChatOpen(true, BoardChatTab.Ai);
        await ViewAt(state, surface, new Point(-120, -60), 1.0);
        await Task.Delay(500);
        if (panel.SurfaceViewForQa(ChatSurfaceId) is not { } view)
        {
            log.AppendLine($"chat: no live view, line {panel.SurfaceForQa(ChatSurfaceId).Shape}");
            window.Close();
            return;
        }
        log.AppendLine($"chat: width {chat.ActualWidth:0}, line \"{panel.SurfaceForQa(ChatSurfaceId).Shape}\", bubble view {view.ActualWidth:0} wide, check boxes {AllIn<LiveCardCheckBox>(view).Count()}, agent {view.AgentState} (ChatStateOf {manager.UiEvents.ChatStateOf(boardId)})");
        Shots.Save((FrameworkElement)window.Content, Path.Combine(dir, "board-ui-9-chat.png"));

        // one check box in the bubble: the surface's file takes it, the board does not
        string file = Path.Combine(aiDir, BoardUiChatStore.Folder, ChatSurfaceId + BoardUiChatStore.FileExtension);
        string before = ChatReading(file, view);
        if (AllIn<LiveCardCheckBox>(view).Skip(3).FirstOrDefault() is { } fourth)
        {
            ((IToggleProvider)UIElementAutomationPeer.CreatePeerForElement(fourth).GetPattern(PatternInterface.Toggle)!).Toggle();
            await Task.Delay(300);
            log.AppendLine($"chat pressed \"{fourth.Label}\": before {before}; after {ChatReading(file, view)}; live cards on the board {state.Doc.Items.Count(i => i.DeletedAt is null && i.Kind == BoardItemKind.Ui)}");
        }
        else
        {
            log.AppendLine($"chat check box: skipped, the check boxes are not drawn; file {before}");
        }

        // the chat dragged to 520 wide: the bubble follows
        chat.ResizeForQa(ChatWideForQa);
        await Task.Delay(400);
        log.AppendLine($"chat at {chat.ActualWidth:0}: bubble view {view.ActualWidth:0} wide");
        Shots.Save((FrameworkElement)window.Content, Path.Combine(dir, "board-ui-10-chat-520.png"));
        chat.ResizeForQa(keptWidth);
        await Task.Delay(400);

        // 보드로 보내기 beside the bubble
        var slot = panel.SurfaceForQa(ChatSurfaceId).Slot!;
        Click(AllIn<SmoothBorder>(slot).First(b => AutomationProperties.GetName(b) == Tr("보드로 보내기", "Send to board")));
        await Task.Delay(500);
        string cardId = state.PrimarySelectedId ?? "";
        var card = state.FindLiveItem(cardId);
        var kept = manager.UiChat.Find(boardId, ChatSurfaceId);
        Rect sight = BoardPanelKit.Sight(state, chat);
        sight.Height -= BoardToolPill.BottomReserve / state.Viewport.Zoom;
        bool inSight = card is not null && sight.Contains(new Rect(card.X, card.Y, card.W, card.H));
        log.AppendLine($"sent to the board: card {cardId}, kind {card?.Kind}, surfaceId {card?.Ui?.SurfaceId} (same as the chat's {card?.Ui?.SurfaceId == ChatSurfaceId}), selected {state.SelectedItemIds.Count}, in sight {inSight}");
        log.AppendLine($"  state carried {(card?.Ui is { } u ? DoneFlags(JsonNode.Parse(u.State.GetRawText())) : "")}; file moved {kept?.Moved}, to the card {kept?.MovedToItemId == cardId}; line \"{panel.SurfaceForQa(ChatSurfaceId).Shape}\", view {(panel.SurfaceViewForQa(ChatSurfaceId) is null ? "gone" : "kept")}");
        Shots.Save((FrameworkElement)window.Content, Path.Combine(dir, "board-ui-11-chat-moved.png"));

        // Ctrl+Z takes the card back and the line says so; Ctrl+Y brings both back; 카드로 가기 selects it again
        state.Undo();
        await Task.Delay(200);
        string undone = panel.SurfaceForQa(ChatSurfaceId).Shape;
        bool deleted = state.FindLiveItem(cardId) is null;
        string again = state.MoveChatSurfaceAt(ChatSurfaceId, 0, 0) ?? "none";
        state.Redo();
        await Task.Delay(200);
        log.AppendLine($"Ctrl+Z: card deleted {deleted}, line \"{undone}\", a second move {again}; Ctrl+Y: line \"{panel.SurfaceForQa(ChatSurfaceId).Shape}\"");
        state.ClearSelection();
        Click(AllIn<Border>(panel.SurfaceForQa(ChatSurfaceId).Slot!).First(b => AutomationProperties.GetName(b) == Tr("카드로 가기", "Go to card")));
        await Task.Delay(700);
        log.AppendLine($"카드로 가기 뒤 selected {state.PrimarySelectedId == cardId}");

        // an external agent's card: its agent button waits for the agent, with 응답 대기 중 and Bloom AI에게 맡기기
        state.SetChatOpen(false);
        state.ClearSelection();
        string externalId = PlaceLive(manager, boardId, PickDate(), -1000, -220, 300);
        state.RefreshSnapshot();
        await Task.Delay(600);
        var external = window.UiCardsForQa.ViewOf(externalId)!;
        var stateBefore = manager.UiEvents.StateOf(boardId, externalId);
        bool pressed = Invoke(external, Tr("일정 확정 요청", "Ask to confirm the date"));
        await Task.Delay(400);
        bool handOver = AllIn<TextBlock>(external).Any(t => t.Text == Tr("Bloom AI에게 맡기기", "Hand off to Bloom AI"));
        log.AppendLine($"external card: button drawn {pressed}, StateOf before {stateBefore}, after {manager.UiEvents.StateOf(boardId, externalId)}, view {external.AgentState}, Bloom AI에게 맡기기 shown {handOver}");
        var ext = state.FindLiveItem(externalId)!;
        await ViewAt(state, surface, new Point(ext.X + (ext.W / 2), ext.Y + (ext.H / 2) - 60), 1.0);
        Shots.Save((FrameworkElement)window.Content, Path.Combine(dir, "board-ui-12-waiting.png"));
        log.AppendLine("running: not shown (the app's board AI runner is the real CLI; a turn is never started in QA)");

        // the placed card out of sight: the undo notice offers 카드로 가기, which selects it and brings it into sight
        await ViewAt(state, surface, new Point(900, 300), 1.0);
        state.SetChatOpen(true, BoardChatTab.Ai);
        await Task.Delay(400);
        panel.PlacedCardForQa(PlacedBatchForQa, externalId);
        await Task.Delay(300);
        var go = AllIn<Border>(panel).Where(b => AutomationProperties.GetName(b) == Tr("카드로 가기", "Go to card")).ToList();
        log.AppendLine($"undo notice of a card out of sight: 카드로 가기 links {go.Count}");
        Shots.Save((FrameworkElement)window.Content, Path.Combine(dir, "board-ui-13-undo-link.png"));
        if (go.LastOrDefault() is { } link)
        {
            state.ClearSelection();
            Click(link);
            await Task.Delay(700);
            Rect seen = BoardPanelKit.Sight(state, chat);
            log.AppendLine($"카드로 가기 뒤 selected {state.PrimarySelectedId == externalId}, in sight {seen.IntersectsWith(new Rect(ext.X, ext.Y, ext.W, ext.H))}");
        }
        window.Close();
    }

    /// The bubble's Progress value as the session has it and the items' done flags as the chat surface's file keeps them.
    private static string ChatReading(string file, LiveCardView view)
    {
        var stored = File.Exists(file) ? JsonNode.Parse(File.ReadAllText(file))?["state"] : null;
        return $"progress {ProgressOf(view)}, file done [{DoneFlags(stored)}]";
    }

    /// The checklist's items ticked in a stored state ("-" when it holds none).
    private static string DoneFlags(JsonNode? stored) =>
        stored?[ChecklistDone] is JsonObject done ? string.Concat(ChecklistKeys.Select(k => done[k]?.GetValue<bool>() == true ? "1" : "0")) : "-";

    /// A left click let go on `element`, raised as WPF raises it (no input reaches the system).
    private static void Click(UIElement element) =>
        element.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });

    /// An external agent's small card: two dates to pick from and a button that sends the pick to that agent.
    private static BoardUi PickDate()
    {
        string program = $"""
            root = Stack([intro, pick, ask])
            $pick = "a"
            intro = TextContent({Q(Tr("두 날짜 가운데 하나를 고르면 일정을 확정합니다.", "Pick one of the two dates and the schedule is settled."))})
            pick = FormControl({Q(Tr("촬영일", "Shoot date"))}, RadioGroup("pick", [RadioItem({Q(Tr("12월 20일", "December 20"))}, "", "a"), RadioItem({Q(Tr("12월 27일", "December 27"))}, "", "b")], null, null, $pick))
            ask = Button({Q(Tr("일정 확정 요청", "Ask to confirm the date"))}, @ToAssistant({Q(Tr("고른 날짜로 일정을 확정해 주세요", "Settle the schedule on the picked date"))}), "primary")
            """;
        return LiveUi("pick-date", Tr("촬영일 고르기", "Pick a shoot date"), program, BoardUi.AgentExternal);
    }
}
