using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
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
using Bloom.Board.Mcp;
using Bloom.Core;
using Bloom.Ui;
using Bloom.Ui.Board;

namespace Bloom.App;

/// `--qa-set board-ui`, second board: the board AI's live card in its chat and an external agent's waiting card. No AI
/// runs: the surface's file is saved as the board AI's board_ui with target chat saves it (BoardUiChatStore), and the
/// lines its turn writes around it go into the AI chat's log as the turn writes them. A check box pressed in the bubble
/// through its automation peer (the file's state read back), the chat at its width and at 520 (board-ui-9-chat,
/// board-ui-10-chat-520), its 보드로 보내기 pressed (the card, its surface id, the line it became;
/// board-ui-11-chat-moved), Ctrl+Z and Ctrl+Y on the move and 카드로 이동; then an external agent's card whose agent
/// button waits (board-ui-12-waiting); and the undo notice of a batch that placed that card, with 카드로 이동 while the
/// card is out of sight (board-ui-13-undo-link). A control the renderer does not draw yet is logged as missing and its
/// step skipped.
internal static partial class Captures
{
    private const string ChatSurfaceId = "shoot-checklist";
    private const double ChatWideForQa = 520;

    /// The batch whose undo notice says it placed the external agent's card.
    private const string PlacedBatchForQa = "qa-placed";

    /// How long a streaming scene lets the chat draw before its picture, and waits at most for the turn's next moment.
    private const int StreamSettleMs = 400;
    private static readonly TimeSpan StreamWait = TimeSpan.FromSeconds(20);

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
        BoardChatLog.Append(aiDir, new BoardChatMessage(BoardAiCoordinator.UndoMessagePrefix + PlacedBatchForQa, BoardAiCoordinator.UndoAuthorId, "AI", "host", Tr($"AI가 라이브 카드 {placed}개를 놓았습니다", $"AI placed {placed} live card"), null, now + 1));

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
        Rect sight = BoardPanelKit.Sight(state);
        sight.Height -= BoardToolRow.BottomReserve / state.Viewport.Zoom;
        bool inSight = card is not null && sight.Contains(new Rect(card.X, card.Y, card.W, card.H));
        log.AppendLine($"sent to the board: card {cardId}, kind {card?.Kind}, surfaceId {card?.Ui?.SurfaceId} (same as the chat's {card?.Ui?.SurfaceId == ChatSurfaceId}), selected {state.SelectedItemIds.Count}, in sight {inSight}");
        log.AppendLine($"  state carried {(card?.Ui is { } u ? DoneFlags(JsonNode.Parse(u.State.GetRawText())) : "")}; file moved {kept?.Moved}, to the card {kept?.MovedToItemId == cardId}; line \"{panel.SurfaceForQa(ChatSurfaceId).Shape}\", view {(panel.SurfaceViewForQa(ChatSurfaceId) is null ? "gone" : "kept")}");
        Shots.Save((FrameworkElement)window.Content, Path.Combine(dir, "board-ui-11-chat-moved.png"));

        // Ctrl+Z takes the card back and the line says so; Ctrl+Y brings both back; 카드로 이동 selects it again
        state.Undo();
        await Task.Delay(200);
        string undone = panel.SurfaceForQa(ChatSurfaceId).Shape;
        bool deleted = state.FindLiveItem(cardId) is null;
        string again = state.MoveChatSurfaceAt(ChatSurfaceId, 0, 0) ?? "none";
        state.Redo();
        await Task.Delay(200);
        log.AppendLine($"Ctrl+Z: card deleted {deleted}, line \"{undone}\", a second move {again}; Ctrl+Y: line \"{panel.SurfaceForQa(ChatSurfaceId).Shape}\"");
        state.ClearSelection();
        Click(AllIn<Border>(panel.SurfaceForQa(ChatSurfaceId).Slot!).First(b => AutomationProperties.GetName(b) == Tr("카드로 이동", "Go to the card")));
        await Task.Delay(700);
        log.AppendLine($"카드로 이동 뒤 selected {state.PrimarySelectedId == cardId}");

        // an external agent's card: its agent button waits for the agent, with AI 응답 대기 중 and Bloom AI에게 맡기기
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

        // the placed card out of sight: the undo notice offers 카드로 이동, which selects it and brings it into sight
        await ViewAt(state, surface, new Point(900, 300), 1.0);
        state.SetChatOpen(true, BoardChatTab.Ai);
        await Task.Delay(400);
        panel.PlacedCardForQa(PlacedBatchForQa, externalId);
        await Task.Delay(300);
        var go = AllIn<Border>(panel).Where(b => AutomationProperties.GetName(b) == Tr("카드로 이동", "Go to the card")).ToList();
        log.AppendLine($"undo notice of a card out of sight: 카드로 이동 links {go.Count}");
        Shots.Save((FrameworkElement)window.Content, Path.Combine(dir, "board-ui-13-undo-link.png"));
        if (go.LastOrDefault() is { } link)
        {
            state.ClearSelection();
            Click(link);
            await Task.Delay(700);
            Rect seen = BoardPanelKit.Sight(state);
            log.AppendLine($"카드로 이동 뒤 selected {state.PrimarySelectedId == externalId}, in sight {seen.IntersectsWith(new Rect(ext.X, ext.Y, ext.W, ext.H))}");
        }
        window.Close();

        await BoardUiStreamScreens(host, dir, log);
    }

    /// The AI tab while a scripted turn writes (QaBoardAiRunner, no CLI): its reply growing in the bubble
    /// (board-ui-stream-1-reply), a chat card half written as a draft, its table at two columns of three and its last
    /// chart not come yet (board-ui-stream-2-card, and in light), and the card landed in the same bubble
    /// (board-ui-stream-3-landed: the draft's view taken over, nothing left of the drafts). The turn's pieces, the
    /// drafts' draws and its time go to the log.
    private static async Task BoardUiStreamScreens(Host host, string dir, StringBuilder log)
    {
        var manager = host.Boards;
        string boardId = manager.Create(Tr("봄 캠페인 촬영", "Spring campaign shoot")).Id;
        if (host.OpenBoard(boardId) is not { } window)
        {
            log.AppendLine("stream board: not opened");
            return;
        }
        for (int i = 0; i < 40 && !window.IsLoaded; i++) await Task.Delay(100);
        var state = window.StateForQa;
        var panel = window.ChatForQa.Panel;
        panel.SurfaceKit.Shell = new QaShell();
        Theme.Apply("dark");
        state.SetChatOpen(true, BoardChatTab.Ai);
        await Task.Delay(StreamSettleMs);

        string reply = Tr("보드의 견적 메모를 다섯 항목으로 정리했습니다.", "I organized the quote notes on the board into five items.");
        var turn = new StreamTurn(reply, Tr("촬영 예산", "Shoot budget"), StreamBudgetProgram());
        QaBoardAiRunner.Shared.Script = turn.PlayAsync;
        var clock = Stopwatch.StartNew();
        try
        {
            var run = await Task.Run(() => manager.Ai.Start(boardId, Tr("촬영 예산을 표와 차트로 정리해 줘", "Summarize the shoot budget in a table and charts")));

            // 1: the reply growing in its bubble
            await turn.Reached(StreamTurn.ReplyStop).WaitAsync(StreamWait);
            await Task.Delay(StreamSettleMs);
            var first = panel.DraftsForQa();
            log.AppendLine($"stream 1, the reply growing: bubble \"{first.Reply}\" ({first.Reply.Length} of {reply.Length} characters), card drafts {first.Cards.Count}");
            Shots.Save((FrameworkElement)window.Content, Path.Combine(dir, "board-ui-stream-1-reply.png"));
            turn.Resume(StreamTurn.ReplyStop);

            // 2: the card half written, in dark and in light
            await turn.Reached(StreamTurn.CardStop).WaitAsync(StreamWait);
            await Task.Delay(StreamSettleMs);
            var second = panel.DraftsForQa();
            var draft = second.Cards.Count > 0 ? second.Cards[0] : null;
            log.AppendLine($"stream 2, the card half written: card drafts {second.Cards.Count}, preview {draft?.IsPreview}, tables {(draft is null ? 0 : AllIn<LiveCardTable>(draft).Count())}, charts {(draft is null ? 0 : AllIn<LiveCardChart>(draft).Count())}, reply bubble \"{second.Reply}\" (stored as a line instead)");
            Shots.Save((FrameworkElement)window.Content, Path.Combine(dir, "board-ui-stream-2-card.png"));
            Theme.Apply("light");
            await Task.Delay(StreamSettleMs);
            Shots.Save((FrameworkElement)window.Content, Path.Combine(dir, "board-ui-stream-2-card-light.png"));
            Theme.Apply("dark");
            await Task.Delay(StreamSettleMs);

            // on the team tab nothing is read while the card goes on; back on the AI tab it is drawn at once
            state.SetChatOpen(true, BoardChatTab.Team);
            int before = panel.DraftsForQa().Draws, pieces = turn.Pieces;
            turn.Resume(StreamTurn.CardStop);
            await Task.Delay(StreamSettleMs);
            int hidden = panel.DraftsForQa().Draws - before, written = turn.Pieces - pieces;
            state.SetChatOpen(true, BoardChatTab.Ai);
            log.AppendLine($"stream, team tab: {written} pieces came, {hidden} draws; back on AI: {panel.DraftsForQa().Draws - before - hidden} draw at once");

            // 3: the call answered, the turn over: the same bubble is the card
            var done = await manager.Ai.WhenDone(run.RunId).WaitAsync(StreamWait);
            clock.Stop();
            await Task.Delay(StreamSettleMs);
            var line = manager.Ai.ReadChat(boardId).LastOrDefault(m => m.AuthorId == BoardAiCoordinator.UiAuthorId);
            string surfaceId = line?.Id[BoardAiCoordinator.UiMessagePrefix.Length..] ?? "";
            var landed = panel.SurfaceViewForQa(surfaceId);
            var end = panel.DraftsForQa();
            log.AppendLine($"stream 3, landed: turn {done?.State}, answer {turn.Answer}");
            log.AppendLine($"  surface {surfaceId}, line \"{panel.SurfaceForQa(surfaceId).Shape}\", the draft's view taken over {draft is not null && ReferenceEquals(landed, draft)}, preview {landed?.IsPreview}, tables {(landed is null ? 0 : AllIn<LiveCardTable>(landed).Count())}, charts {(landed is null ? 0 : AllIn<LiveCardChart>(landed).Count())}; drafts left {end.Cards.Count}, reply bubble \"{end.Reply}\"");
            log.AppendLine($"  the script: {turn.Pieces} pieces, {end.Draws} draws of the drafts, {clock.ElapsedMilliseconds - turn.PausedMs} ms writing ({turn.PausedMs} ms held for the pictures)");
            Shots.Save((FrameworkElement)window.Content, Path.Combine(dir, "board-ui-stream-3-landed.png"));
        }
        catch (TimeoutException)
        {
            log.AppendLine($"stream: the scripted turn did not reach its next moment ({turn.Pieces} pieces played)");
        }
        finally
        {
            QaBoardAiRunner.Shared.Script = null;
            turn.ResumeAll();
            Theme.Apply(Settings.Current.Theme);
            window.Close();
        }
    }

    /// The chat card of the streaming scenes: a heading, a stacked bar, a three-column table and a grouped bar.
    private static string StreamBudgetProgram()
    {
        string items = DataList(Tr("스튜디오", "Studio"), Tr("모델", "Model"), Tr("소품", "Props"), Tr("보정", "Retouching"), Tr("식비", "Meals"));
        string states = DataList(Tr("확정", "Confirmed"), Tr("확정", "Confirmed"), Tr("견적 중", "Pending quote"), Tr("확정", "Confirmed"), Tr("예상", "Estimated"));
        string weeks = DataList(Tr("1주", "W1"), Tr("2주", "W2"), Tr("3주", "W3"), Tr("4주", "W4"));
        var (item, amount, state) = BudgetHeads();
        return $"""
            root = Stack([head, split, budget, spend])
            head = TextContent({Q(Tr("봄 캠페인 촬영 예산", "Spring campaign shoot budget"))}, "large-heavy")
            split = SingleStackedBarChart({items}, [120, 90, 45, 60, 25])
            budget = Table([Col({Q(item)}, {items}), Col({Q(amount)}, [120, 90, 45, 60, 25], "number"), Col({Q(state)}, {states})])
            spend = BarChart({weeks}, [Series({Q(Tr("계획", "Plan"))}, [80, 90, 100, 70]), Series({Q(Tr("집행", "Done"))}, [75, 98, 58, null])])
            """;
    }

    /// One scripted board AI turn as a real runner reports it: the reply in pieces of a few characters and then whole,
    /// then a board_ui call to the chat (its arguments in pieces, boardId, batchId, target and title before program),
    /// made through the turn's own board MCP pipe as the CLI would. It holds at two moments until the scene took its
    /// picture: the reply at three fifths, and the card's table at two of its three columns.
    private sealed class StreamTurn(string reply, string title, string program)
    {
        public const int ReplyStop = 0, CardStop = 1;
        private const int TextPiece = 3, JsonPiece = 6, PieceMs = 20, PipeConnectMs = 5000;
        private const string CallId = "toolu_qa_stream";
        private const string ThirdColumn = "Col(";

        private readonly TaskCompletionSource[] reached = [new(TaskCreationOptions.RunContinuationsAsynchronously), new(TaskCreationOptions.RunContinuationsAsynchronously)];
        private readonly TaskCompletionSource[] resume = [new(TaskCreationOptions.RunContinuationsAsynchronously), new(TaskCreationOptions.RunContinuationsAsynchronously)];
        private readonly Stopwatch paused = new();

        public int Pieces { get; private set; }

        public long PausedMs => paused.ElapsedMilliseconds;

        /// The pipe's answer to the call ("none" until it came).
        public string Answer { get; private set; } = "none";

        public Task Reached(int stop) => reached[stop].Task;

        public void Resume(int stop) => resume[stop].TrySetResult();

        public void ResumeAll()
        {
            foreach (var go in resume) go.TrySetResult();
        }

        public async Task<BoardAiRunResult> PlayAsync(BoardAiLaunch launch, Action<BoardAiEvent> emit, CancellationToken ct)
        {
            await Task.Yield();
            int replyStop = reply.Length * 3 / 5;
            for (int at = 0; at < reply.Length; at += TextPiece)
            {
                if (at >= replyStop) await Hold(ReplyStop, ct);
                emit(new BoardAiTextDelta(reply.Substring(at, Math.Min(TextPiece, reply.Length - at))));
                await Piece(ct);
            }
            emit(new BoardAiText(reply));

            // the batch id the system prompt gives the agent: the launch's without the MCP's prefix
            var args = new JsonObject
            {
                ["boardId"] = launch.BoardId,
                ["batchId"] = launch.BatchId["mcp-".Length..],
                ["target"] = BoardMcpUiCall.TargetChat,
                ["title"] = title,
                ["program"] = program,
            };
            string json = args.ToJsonString(QuoteOptions);
            int cardStop = NthIndex(json, ThirdColumn, 3);
            emit(new BoardAiToolStart(CallId, BoardMcpPolicy.UiTool));
            for (int at = 0; at < json.Length; at += JsonPiece)
            {
                if (at >= cardStop) await Hold(CardStop, ct);
                emit(new BoardAiToolInputDelta(CallId, json.Substring(at, Math.Min(JsonPiece, json.Length - at))));
                await Piece(ct);
            }
            emit(new BoardAiToolCall(BoardMcpPolicy.UiTool));
            emit(new BoardAiToolEnd(CallId));
            Answer = await CallAsync(PipeOf(launch.McpConfigJson), BoardMcpPolicy.UiTool, args, ct);
            return new BoardAiRunResult(true);
        }

        private async Task Piece(CancellationToken ct)
        {
            Pieces++;
            await Task.Delay(PieceMs, ct);
        }

        /// Tells the scene the moment came and waits until it took its picture (once per moment).
        private async Task Hold(int stop, CancellationToken ct)
        {
            if (reached[stop].Task.IsCompleted) return;
            paused.Start();
            reached[stop].TrySetResult();
            await resume[stop].Task.WaitAsync(ct);
            paused.Stop();
        }

        /// Where `part` occurs for the `n`th time (the text's end when it does not).
        private static int NthIndex(string text, string part, int n)
        {
            int at = -1;
            for (int i = 0; i < n; i++)
            {
                at = text.IndexOf(part, at + 1, StringComparison.Ordinal);
                if (at < 0) return text.Length;
            }
            return at;
        }

        /// The pipe the turn's --mcp-config points its board relay at.
        private static string PipeOf(string mcpConfig) =>
            JsonNode.Parse(mcpConfig)?["mcpServers"]?[BoardAiCoordinator.ServerName]?["args"]?[1]?.GetValue<string>() ?? "";

        /// One tools/call on the board MCP pipe, as the board relay sends it; the answer's line.
        private static async Task<string> CallAsync(string pipeName, string tool, JsonObject arguments, CancellationToken ct)
        {
            using var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            await pipe.ConnectAsync(PipeConnectMs, ct);
            using var writer = new StreamWriter(pipe, new UTF8Encoding(false), 4096, leaveOpen: true) { AutoFlush = true, NewLine = "\n" };
            using var reader = new StreamReader(pipe, new UTF8Encoding(false), false, 4096, leaveOpen: true);
            var request = new JsonObject
            {
                ["jsonrpc"] = "2.0",
                ["id"] = 1,
                ["method"] = "tools/call",
                ["params"] = new JsonObject { ["name"] = tool, ["arguments"] = arguments.DeepClone() },
            };
            await writer.WriteLineAsync(request.ToJsonString().AsMemory(), ct);
            string answer = await reader.ReadLineAsync(ct) ?? "";
            return answer.Contains("\"isError\":true", StringComparison.Ordinal) ? "refused: " + answer : "ok";
        }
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

    /// A left press on `element` and its letting go, raised as WPF raises them (no input reaches the system).
    private static void Click(UIElement element)
    {
        foreach (var part in new[] { UIElement.MouseLeftButtonDownEvent, UIElement.MouseLeftButtonUpEvent })
            element.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = part });
    }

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
