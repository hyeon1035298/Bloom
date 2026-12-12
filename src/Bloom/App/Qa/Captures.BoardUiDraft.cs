using System;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using Bloom.Board.App;
using Bloom.Board.Core;
using Bloom.Board.Mcp;
using Bloom.Core;
using Bloom.Ui;
using Bloom.Ui.Board;

namespace Bloom.App;

/// `--qa-set board-ui`, the board AI's draft cards (board-ui-draft-*.png). No AI runs: QaBoardAiRunner.Shared plays two
/// scripted turns that raise the events the real runner raises (the reply and board_ui's arguments in pieces of a few
/// characters) and make board_ui's call themselves through the turn's own board MCP pipe. The first turn writes a
/// budget card with no place given: its draft card stands empty on its spot (board-ui-draft-1-placed), half written
/// (2-half), then the card lands there and the chat shows the undo notice (3-landed); the draft's spot and the card's are
/// read back. The second gives x and y far to the right: the edge mark with the view left as it was (4-edge), pressed,
/// then 30% where only the frame and the header show (5-zoom30), then stopped, after which no draft is left and the
/// board holds no card of it. What each step found is in board-ui.txt.
internal static partial class Captures
{
    /// Characters per argument piece and the pause after each, as the CLI sends them (a few characters, a few ms apart).
    private const int DraftPiece = 6, DraftPieceMs = 8;

    /// The scene's zoom for the first turn, and the spot the second turn asks for (far right of what is in sight).
    private const double DraftZoom = 0.8, DraftFarX = 2600, DraftFarY = -40;

    /// The longest a scene or a script waits for the other.
    private static readonly TimeSpan DraftWait = TimeSpan.FromSeconds(20);

    private static readonly JsonSerializerOptions DraftJson = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static async Task BoardUiDraftScreens(Host host, string dir, StringBuilder log)
    {
        var manager = host.Boards;
        string boardId = manager.Create(Tr("봄 캠페인", "Spring campaign")).Id;
        string png = Path.Combine(dir, "ref.png");
        SavePng(Dashboard(), png);
        string imageId = Host.AddImageCard(manager, boardId, png);
        if (host.OpenBoard(boardId) is not { } window)
        {
            log.AppendLine("draft board: not opened");
            return;
        }
        try
        {
            for (int i = 0; i < 40 && !window.IsLoaded; i++) await Task.Delay(100);
            var state = window.StateForQa;
            var surface = window.SurfaceForQa;
            var layer = surface.DraftLayer;
            window.UiCardsForQa.Kit.Shell = new QaShell();
            window.ChatForQa.Panel.SurfaceKit.Shell = window.UiCardsForQa.Kit.Shell;
            state.RefreshSnapshot();
            // a mood board and a note on the left, as the approved look has them
            state.ApplyOps([Moved(state, imageId, 0, 0, 250, 170, 0, state.NextZ())]);
            var note = BoardItem.Create(BoardItemKind.Sticky);
            note.Sticky!.Text = Tr("견적은 3월 첫 주까지 받기", "Get quotes by the first week of March");
            (note.X, note.Y, note.W, note.H, note.Z) = (275, 0, 158, 158, state.NextZ());
            state.ApplyOps([state.Session.Ops.UpsertItem(note)]);
            state.SetChatOpen(true, BoardChatTab.Ai);
            await ViewAt(state, surface, new Point(520, 200), DraftZoom);

            await DraftFirstTurn(manager, state, surface, window, dir, log);
            await DraftSecondTurn(manager, state, surface, layer, window, dir, log);
        }
        catch (Exception e)
        {
            log.AppendLine("draft scenes error: " + e);
        }
        finally
        {
            QaBoardAiRunner.Shared.Script = null;
            window.Close();
        }
    }

    /// The budget card written with no place given: placed, half written, landed.
    private static async Task DraftFirstTurn(BoardManager manager, BoardUiState state, WpfBoardSurface surface, BoardWindow window, string dir, StringBuilder log)
    {
        var layer = surface.DraftLayer;
        string title = Tr("촬영 예산", "Shoot budget");
        string head = $"root = Stack([head, split, budget])\nhead = TextContent({Q(Tr("봄 캠페인 촬영 예산", "Spring campaign shoot budget"))}, \"large-heavy\")";
        string program = BudgetProgram().Replace("root = Stack([split, budget])", head, StringComparison.Ordinal);
        var turn = new DraftTurn(title, program, null, null)
        {
            Before = Tr("견적 메모의 다섯 항목을 정리해 보드에 놓겠습니다.", "I'll organize the five items from the quote notes and put them on the board."),
            After = Tr("촬영 예산 카드를 보드에 놓았습니다. 합계는 340만 원입니다.", "The shoot budget card is on the board. The total is 3.4 million won."),
        };
        int cardsBefore = UiCardCount(state);
        int itemsBefore = manager.Snapshot(state.BoardId).Items.Count;
        var run = StartDraftTurn(manager, state.BoardId, turn, Tr("촬영 예산을 표와 차트로 정리해서 보드에 놓아 줘", "Put the shoot budget on the board as a table and chart"));

        await turn.Placed.Reached.Task.WaitAsync(DraftWait);
        await Task.Delay(200);
        var spot = layer.Keys.Select(layer.BoundsOf).FirstOrDefault();
        if (spot is { } first) await DraftInSight(state, surface, first);
        log.AppendLine($"draft placed: draft cards {layer.Count}, spot {Box(spot)}, live cards on the board {UiCardCount(state)} (before {cardsBefore}), marks {layer.Marks.Count()}");
        Shots.Save((FrameworkElement)window.Content, Path.Combine(dir, "board-ui-draft-1-placed.png"));
        turn.Placed.Go.TrySetResult();

        await turn.Half.Reached.Task.WaitAsync(DraftWait);
        await Task.Delay(400);
        var half = layer.Keys.Select(layer.BoundsOf).FirstOrDefault();
        log.AppendLine($"draft half written: spot {Box(half)}, live cards on the board {UiCardCount(state)}, board items {manager.Snapshot(state.BoardId).Items.Count} (before the turn {itemsBefore}, the turn's task card one more)");
        Shots.Save((FrameworkElement)window.Content, Path.Combine(dir, "board-ui-draft-2-half.png"));
        turn.Half.Go.TrySetResult();

        await turn.Landed.Reached.Task.WaitAsync(DraftWait);
        var written = layer.Keys.Select(layer.BoundsOf).FirstOrDefault();
        await Task.Delay(900);
        var placed = state.Doc.Items.Where(i => i.DeletedAt is null && i.Kind == BoardItemKind.Ui).ToList();
        var card = placed.Count > 0 ? placed[^1] : null;
        bool same = spot is { } s && card is not null && s.X == card.X && s.Y == card.Y && s.Width == card.W;
        log.AppendLine($"draft landed: answer {turn.Answer}");
        log.AppendLine($"  draft placed at {Box(spot)}, when the card was written {Box(written)}; card at ({card?.X:0}, {card?.Y:0}) {card?.W:0}x{card?.H:0}; same top-left and width {same}, same height {written is { } w && card is not null && Math.Abs(w.Height - card.H) < 1}; draft cards left {layer.Count}, card's view {(card is not null && window.UiCardsForQa.ViewOf(card.Id) is { IsPreview: false } ? "live" : "none")}");
        Shots.Save((FrameworkElement)window.Content, Path.Combine(dir, "board-ui-draft-3-landed.png"));
        turn.Landed.Go.TrySetResult();
        var end = await manager.Ai.WhenDone(run.RunId).WaitAsync(DraftWait);
        await Task.Delay(300);
        log.AppendLine($"first turn: {end?.State}, {turn.Pieces} argument pieces over {turn.Took.TotalSeconds:0.0} s, draft cards left {layer.Count}");
    }

    /// The checklist asked far to the right: the edge mark, pressed; 30%; then stopped.
    private static async Task DraftSecondTurn(BoardManager manager, BoardUiState state, WpfBoardSurface surface, BoardDraftLayer layer, BoardWindow window, string dir, StringBuilder log)
    {
        await ViewAt(state, surface, new Point(520, 200), DraftZoom);
        var turn = new DraftTurn(Tr("촬영 준비 체크리스트 2차 초안", "Shoot prep checklist, second draft"), Checklist().Program, DraftFarX, DraftFarY)
        {
            Before = Tr("체크리스트를 보드 오른쪽에 놓겠습니다.", "I'll put the checklist on the right side of the board."),
        };
        turn.Placed.Go.TrySetResult(); // only its half-written moment is shown
        int cards = UiCardCount(state);
        var run = StartDraftTurn(manager, state.BoardId, turn, Tr("체크리스트도 오른쪽에 놓아 줘", "Put a checklist on the right too"));
        await turn.Half.Reached.Task.WaitAsync(DraftWait);
        await Task.Delay(400);
        var marks = layer.Marks.ToList();
        var spot = layer.Keys.Select(layer.BoundsOf).FirstOrDefault();
        log.AppendLine($"draft out of sight: spot {Box(spot)}, marks {marks.Count}" + string.Concat(marks.Select(m => $", \"{BoardDraftEdgeMarker.Shown(m.Title)}\" toward ({m.Toward.X:0},{m.Toward.Y:0}) at {Box(m.At)}")));
        Rect sight = state.Viewport.WorldToScreen(BoardPanelKit.Sight(state, surface));
        log.AppendLine($"  sight on the surface {Box(sight)}: mark inside it {marks.All(m => sight.Contains(m.At))}");
        Shots.Save((FrameworkElement)window.Content, Path.Combine(dir, "board-ui-draft-4-edge.png"));

        if (marks.FirstOrDefault() is { } mark)
        {
            // a press on the mark as WPF raises it (no input reaches the system)
            mark.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = Mouse.MouseDownEvent });
            mark.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });
            await Task.Delay(700);
            Rect seen = BoardPanelKit.Sight(state, surface);
            log.AppendLine($"mark pressed: draft in sight {spot is { } s && seen.IntersectsWith(s)}, marks {layer.Marks.Count()}, zoom {state.Viewport.Zoom:0.00}, selected {state.SelectedItemIds.Count}");
        }

        if (spot is { } at)
        {
            await ViewAt(state, surface, new Point(at.X + (at.Width / 2), at.Y + (at.Height / 2)), 0.3);
            var body = AllIn<LiveCardDraftView>(layer).FirstOrDefault();
            log.AppendLine($"draft at 30%: body {body?.Visibility}, marks {layer.Marks.Count()}");
            Shots.Save((FrameworkElement)window.Content, Path.Combine(dir, "board-ui-draft-5-zoom30.png"));
        }

        manager.Ai.Stop(run.RunId);
        var end = await manager.Ai.WhenDone(run.RunId).WaitAsync(DraftWait);
        await Task.Delay(300);
        log.AppendLine($"second turn stopped: {end?.State}, draft cards left {layer.Count}, marks {layer.Marks.Count()}, live cards on the board {UiCardCount(state)} (before {cards})");
    }

    /// Starts a board AI turn played by `turn` (never one with no script).
    private static BoardAiRunInfo StartDraftTurn(BoardManager manager, string boardId, DraftTurn turn, string prompt)
    {
        QaBoardAiRunner.Shared.Script = turn.Play;
        return manager.Ai.Start(boardId, prompt);
    }

    /// The view moved (as the user would move it) so everything on the board and the draft card `draft` are in sight left
    /// of the chat, at `most` (DraftZoom unless given) or less.
    private static async Task DraftInSight(BoardUiState state, WpfBoardSurface surface, Rect draft, double most = DraftZoom)
    {
        const double Room = 80, Tall = 340;
        Rect all = BoardUiState.ComputeContentBounds(state.Doc);
        all.Union(new Rect(draft.X, draft.Y, draft.Width, Tall));
        double sightWidth = state.Viewport.WorldToScreen(BoardPanelKit.Sight(state, surface)).Width;
        double zoom = Math.Min(most, (sightWidth - Room) / all.Width);
        state.Viewport.SetZoom(zoom);
        state.Viewport.PanX = (sightWidth * 0.5) - ((all.X + (all.Width * 0.5)) * zoom);
        state.Viewport.PanY = (surface.ActualHeight * 0.45) - ((all.Y + (all.Height * 0.5)) * zoom);
        state.NotifyViewportChanged();
        await Task.Delay(400);
    }

    private static int UiCardCount(BoardUiState state) => state.Doc.Items.Count(i => i.DeletedAt is null && i.Kind == BoardItemKind.Ui);

    private static string Box(Rect? r) => r is { } b ? $"({b.X:0}, {b.Y:0}) {b.Width:0}x{b.Height:0}" : "none";

    /// One scripted turn: the reply, a board_ui call for a new board card written in pieces, its call through the turn's
    /// board MCP pipe, and a closing reply. It waits at three moments (the program begun, half of it come, the card
    /// written) until the scene lets it go; a stop ends it where it waits.
    private sealed class DraftTurn(string title, string program, double? x, double? y)
    {
        public string Before { get; init; } = "";

        public string After { get; init; } = "";

        public DraftMoment Placed { get; } = new();

        public DraftMoment Half { get; } = new();

        public DraftMoment Landed { get; } = new();

        /// board_ui's answer line, as the pipe gave it.
        public string Answer { get; private set; } = "";

        public int Pieces { get; private set; }

        public TimeSpan Took { get; private set; }

        public async Task<BoardAiRunResult> Play(BoardAiLaunch launch, Action<BoardAiEvent> emit, CancellationToken ct)
        {
            Say(Before, emit);
            var args = new JsonObject { ["boardId"] = launch.BoardId, ["batchId"] = launch.BatchId["mcp-".Length..], ["target"] = BoardMcpUiCall.TargetBoard, ["title"] = title };
            if (x is { } ax) args["x"] = ax;
            if (y is { } ay) args["y"] = ay;
            args["program"] = program;
            string json = args.ToJsonString(DraftJson);
            int begun = json.IndexOf("\"program\":\"", StringComparison.Ordinal) + "\"program\":\"".Length;
            int middle = begun + ((json.Length - begun) / 2);
            const string callId = "toolu_qa_draft";
            var clock = System.Diagnostics.Stopwatch.StartNew();
            emit(new BoardAiToolStart(callId, BoardMcpPolicy.UiTool));
            for (int at = 0; at < json.Length; at += DraftPiece)
            {
                int end = Math.Min(json.Length, at + DraftPiece);
                emit(new BoardAiToolInputDelta(callId, json[at..end]));
                Pieces++;
                await Task.Delay(DraftPieceMs, ct);
                if (at < begun && end >= begun) await Placed.Wait(ct);
                if (at < middle && end >= middle) await Half.Wait(ct);
            }
            Took = clock.Elapsed;
            emit(new BoardAiToolCall(BoardMcpPolicy.UiTool));
            emit(new BoardAiToolEnd(callId));
            Answer = await CallBoardUi(launch, args, ct);
            await Landed.Wait(ct);
            Say(After, emit);
            return new BoardAiRunResult(true);
        }

        private static void Say(string text, Action<BoardAiEvent> emit)
        {
            if (text.Length == 0) return;
            for (int at = 0; at < text.Length; at += DraftPiece) emit(new BoardAiTextDelta(text[at..Math.Min(text.Length, at + DraftPiece)]));
            emit(new BoardAiText(text));
        }

        /// board_ui called as the CLI calls it: the board server the launch's MCP config names, over its pipe.
        private static async Task<string> CallBoardUi(BoardAiLaunch launch, JsonObject args, CancellationToken ct)
        {
            using var config = JsonDocument.Parse(launch.McpConfigJson);
            string pipeName = config.RootElement.GetProperty("mcpServers").GetProperty(BoardAiCoordinator.ServerName).GetProperty("args")[1].GetString() ?? "";
            using var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            await pipe.ConnectAsync(5000, ct);
            using var writer = new StreamWriter(pipe, new UTF8Encoding(false), 4096, leaveOpen: true) { AutoFlush = true, NewLine = "\n" };
            using var reader = new StreamReader(pipe, new UTF8Encoding(false), false, 4096, leaveOpen: true);
            var call = new JsonObject
            {
                ["jsonrpc"] = "2.0",
                ["id"] = 1,
                ["method"] = "tools/call",
                ["params"] = new JsonObject { ["name"] = BoardMcpPolicy.UiTool, ["arguments"] = args.DeepClone() },
            };
            await writer.WriteLineAsync(call.ToJsonString(DraftJson));
            string answer = await reader.ReadLineAsync(ct) ?? "";
            // the tool's own answer is the text of the result's first content block
            string? text = JsonNode.Parse(answer)?["result"]?["content"]?[0]?["text"]?.GetValue<string>();
            return text is not null && JsonNode.Parse(text) is JsonObject told ? $"change {told["change"]}, where {told["where"]}, errors {told["errors"]?.AsArray().Count}" : answer;
        }
    }

    /// A moment of a scripted turn: the script says it is there and waits until the scene lets it go.
    private sealed class DraftMoment
    {
        public TaskCompletionSource Reached { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Go { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task Wait(CancellationToken ct)
        {
            Reached.TrySetResult();
            await Go.Task.WaitAsync(DraftWait, ct);
        }
    }
}
