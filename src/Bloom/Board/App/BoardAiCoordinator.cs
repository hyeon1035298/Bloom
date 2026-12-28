using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Board.Core;
using Bloom.Board.Mcp;
using Bloom.Core;

namespace Bloom.Board.App;

internal enum BoardAiRunState
{
    Running,
    Done,
    Failed,
    Stopped,
}

/// A board AI turn as the chat panel shows it. TaskItemId is its AI task card; BatchIds the MCP batches it made.
internal sealed record BoardAiRunInfo(string RunId, string BoardId, string TaskItemId, BoardAiRunState State, IReadOnlyList<string> BatchIds, string? Error);

/// A message of the AI stream (the user's prompt, the assistant's text, an undo notice), kept in the
/// board's ai\chat.jsonl, apart from the team chat and never shared.
internal sealed record BoardAiMessage(string RunId, string BoardId, BoardChatMessage Message);

/// A tool the agent called, for the chat's status line. BatchId is the batch the run's writes go under.
internal sealed record BoardAiToolBadge(string RunId, string BoardId, string Tool, string BatchId);

/// A batch the run made: its notice's [AI 작업 실행 취소] calls BoardManager.UndoAiBatch(BoardId, BatchId).
internal sealed record BoardAiUndo(string RunId, string BoardId, string BatchId, string Summary, int Count)
{
    /// The live card the batch placed (board_ui), so the notice can offer to go to it when it is off screen; null for
    /// any other batch.
    public string? ItemId { get; init; }
}

/// The board chat's AI tab: one turn at a time per board, run by an IBoardAiRunner that reaches the board only through
/// `Bloom.exe --board-mcp <pipe>` (BuildMcpConfig: that server and no other; never `pc`, ADR 0003). The turn's AI task
/// card shows Running until it ends; its messages and the MCP batches it made (each undoable in one click) go to the AI
/// stream and the listeners, the tools it calls to the listeners only; [중지] ends it.
internal sealed partial class BoardAiCoordinator : IDisposable
{
    public const string ServerName = BoardMcpHandler.Server;
    public const string BoardMcpFlag = "--board-mcp";
    public const string AiChatFolder = "ai";

    /// The AI stream's authors.
    public const string AiAuthorId = "bloom-ai";
    public const string ToolAuthorId = "bloom-ai-tool"; // tool badges a board's AI log may hold: not written, skipped when shown
    public const string UndoAuthorId = "bloom-ai-undo";
    public const string UiAuthorId = "bloom-ai-ui"; // a live surface in the chat (BoardUiChatStore)

    /// An undo notice's message id: this, then the batch id.
    public const string UndoMessagePrefix = "undo-";

    /// A chat surface line's message id: this, then the surface id.
    public const string UiMessagePrefix = "ui-";

    private const string ToolPrefix = "mcp__" + ServerName + "__";

    private readonly BoardManager manager;
    private readonly IBoardAiRunner runner;
    private readonly object gate = new();
    private readonly Dictionary<string, Run> runs = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Run> active = new(StringComparer.Ordinal); // board id →
    private int disposed;

    public BoardAiCoordinator(BoardManager manager, IBoardAiRunner runner)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentNullException.ThrowIfNull(runner);
        this.manager = manager;
        this.runner = runner;
        manager.Changed += OnBoardChanged;
    }

    /// The tools a run may call without asking: web search, five board tools (the policy still asks the user before a
    /// destructive delete), the two lab tools and board_ui. Not board_export_frame: the run has no Read tool to look at
    /// the PNG it would make. Not board_ui_library: the system prompt carries its guide already. Not board_ui_events: the
    /// board AI gets its cards' events as new turns.
    public static IReadOnlyList<string> AllowedTools { get; } =
    [
        "WebSearch",
        .. new[]
        {
            BoardMcpPolicy.ListTool, BoardMcpPolicy.ReadTool, BoardMcpPolicy.AddTool, BoardMcpPolicy.UpdateTool, BoardMcpPolicy.DeleteTool,
            BoardMcpPolicy.LabListTool, BoardMcpPolicy.LabAddTool, BoardMcpPolicy.UiTool,
        }.Select(t => ToolPrefix + t),
    ];

    /// A run's own board MCP pipe: `Bloom.exe --board-mcp <this>` reaches a server that serves the run's board only.
    public static string RunPipeName(string runId) => Paths.Pipe($"board-mcp-{runId}");

    public event Action<BoardAiMessage>? MessageAppended;

    public event Action<BoardAiToolBadge>? ToolUsed;

    public event Action<BoardAiUndo>? UndoAvailable;

    public event Action<BoardAiRunInfo>? RunChanged;

    /// What the board's turn is writing changed (DraftOf), or the turn ended and its drafts went (any thread).
    public event Action<string>? DraftChanged;

    /// The whole --mcp-config: the board relay (`<command> --board-mcp <pipe>`) as the only server.
    public static string BuildMcpConfig(string command, string pipeName)
    {
        ArgumentException.ThrowIfNullOrEmpty(command);
        ArgumentException.ThrowIfNullOrEmpty(pipeName);
        var server = new JsonObject { ["type"] = "stdio", ["command"] = command, ["args"] = new JsonArray(BoardMcpFlag, pipeName) };
        return new JsonObject { ["mcpServers"] = new JsonObject { [ServerName] = server } }.ToJsonString();
    }

    /// A tool's name without the board server's MCP prefix.
    public static string ToolName(string raw) => raw.StartsWith(ToolPrefix, StringComparison.Ordinal) ? raw[ToolPrefix.Length..] : raw;

    /// The batch an undo notice of the AI stream names; null for any other message.
    public static string? BatchIdOf(BoardChatMessage message) =>
        message.AuthorId == UndoAuthorId && message.Id.StartsWith(UndoMessagePrefix, StringComparison.Ordinal) ? message.Id[UndoMessagePrefix.Length..] : null;

    /// The AI stream of the board, oldest first.
    public IReadOnlyList<BoardChatMessage> ReadChat(string boardId) => BoardChatLog.ReadAll(Path.Combine(manager.BoardDir(boardId), AiChatFolder));

    public BoardAiRunInfo? Find(string runId)
    {
        lock (gate) return runs.TryGetValue(runId, out var run) ? run.Info() : null;
    }

    public BoardAiRunInfo? ActiveOn(string boardId)
    {
        lock (gate) return active.TryGetValue(boardId, out var run) ? run.Info() : null;
    }

    /// What the board's running turn is writing right now; null when no turn runs there.
    public BoardAiDrafts? DraftOf(string boardId)
    {
        lock (gate) return active.TryGetValue(boardId, out var run) ? run.Drafts : null;
    }

    /// board_ui answered a call on the board (BoardMcpPolicy.OnUiCall): the draft the running turn kept for it goes, its
    /// card being where the answer says (or nowhere, when it was refused). A card it placed is kept for the undo notice
    /// of its batch, which comes right after this on the same thread (Link).
    internal void OnUiCall(string boardId, BoardMcpUiCall call, BoardMcpUiResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        Run? run;
        lock (gate) active.TryGetValue(boardId, out run);
        if (run is null) return;
        if (result is { Errors.Count: 0, Change: BoardMcpUiResult.ChangeCreated, Where: BoardMcpUiCall.TargetBoard, ItemId: { } itemId }) run.Placed(result.BatchId, itemId);
        if (run.Drafts?.Close(call, result) == true) BoardManager.Raise(DraftChanged, boardId);
    }

    /// Ends when the run does (at once for an unknown id).
    public Task<BoardAiRunInfo?> WhenDone(string runId)
    {
        lock (gate) return runs.TryGetValue(runId, out var run) ? run.Done.Task! : Task.FromResult<BoardAiRunInfo?>(null);
    }

    /// Starts a turn on an open board, with `sourceItemIds` as the cards it is about: the AI task card appears beside
    /// them, Running, and a board MCP of the turn's own starts listening on RunPipeName, its policy scoped to this board
    /// (BoardMcpPolicy.ScopedTo: the user's other boards are out of its reach) and stopped when the turn ends. `shown` is
    /// what the chat and the task card show as the user's words when the prompt itself is not (a live card's action: its
    /// userMessage, the prompt being the action's material). Throws InvalidOperationException while another turn runs on
    /// this board, and KeyNotFoundException for a board that is not open: its window closed as the turn was asked for, and
    /// a turn never opens it again.
    public BoardAiRunInfo Start(string boardId, string prompt, IReadOnlyList<string>? sourceItemIds = null, string? shown = null)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref disposed) != 0, this);
        prompt = (prompt ?? "").Trim();
        if (prompt.Length == 0) throw new ArgumentException("A prompt is needed.", nameof(prompt));
        string said = string.IsNullOrWhiteSpace(shown) ? prompt : shown.Trim();
        var doc = Now();
        var sources = (sourceItemIds ?? []).Where(id => doc.Items.Exists(i => i.Id == id && i.DeletedAt is null)).Distinct(StringComparer.Ordinal).ToList();
        string runId = BoardOpFactory.NewId();
        string batchHint = "run-" + runId;
        var card = TaskCard(doc, said, sources);
        var run = new Run(runId, boardId, "mcp-" + batchHint, card.Id, new BoardAiDrafts(boardId, Now));
        lock (gate)
        {
            if (active.ContainsKey(boardId)) throw new InvalidOperationException("An AI turn is running on this board already.");
            active[boardId] = run;
            runs[runId] = run;
        }
        string runPipe = RunPipeName(runId);
        try
        {
            manager.ApplySystem(boardId, manager.ReadOpen(boardId, s => new[] { s.Ops.UpsertItem(card) }));
            run.Mcp = new BoardMcpHost(new BoardMcpHandler(manager.McpPolicy.ScopedTo(boardId)), runPipe);
            run.Mcp.Start();
        }
        catch
        {
            lock (gate)
            {
                active.Remove(boardId);
                runs.Remove(runId);
            }
            run.Mcp?.Dispose();
            throw;
        }
        Append(run, manager.ActorId, Tr("나", "Me"), said, null);
        var launch = new BoardAiLaunch(boardId, runId, run.BatchId, prompt, BuildSystemPrompt(doc, sources, batchHint),
            BuildMcpConfig(manager.BoardMcpCommand, runPipe), AllowedTools);
        BoardManager.Raise(RunChanged, run.Info());
        _ = Task.Run(() => RunAsync(run, launch));
        return run.Info();

        BoardDoc Now() => manager.ReadOpen(boardId, s => s.Snapshot());
    }

    /// The board was just opened, and nothing else has it yet: a task card left Running by a turn that ended while the
    /// board was closed says how it ended; one no turn of this Bloom is behind was stopped with the Bloom that ran it. A
    /// turn that has not ended yet brings its card up to date itself (Finish), and a lab job's card follows its session
    /// (BoardLabBridge). Only the open board is changed, so one whose files cannot be written opens all the same; it is
    /// written with the board's next save.
    internal void SettleCards(BoardSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        foreach (var card in session.Snapshot().Items)
        {
            if (card is not { DeletedAt: null, AiTask: { Status: AiTaskStatus.Running, LabSessionId: not { Length: > 0 } } }) continue;
            Run? run;
            lock (gate)
            {
                run = runs.Values.FirstOrDefault(r => r.TaskItemId == card.Id);
                if (run is { State: BoardAiRunState.Running }) continue;
            }
            session.Reducer.ApplyAll(EndOps(session.Ops, card.Id, run));
        }
    }

    /// [중지]: the run ends (its runner is canceled); its card says it was stopped. False when it is not running.
    public bool Stop(string runId)
    {
        Run? run;
        lock (gate)
            if (!runs.TryGetValue(runId, out run) || run.State != BoardAiRunState.Running) return false;
        run.Cancel.Cancel();
        return true;
    }

    /// Stops the board's turn, if one runs (the board is closing).
    public void StopBoard(string boardId)
    {
        Run? run;
        lock (gate)
            if (!active.TryGetValue(boardId, out run)) return;
        run.Cancel.Cancel();
    }

    /// Every batch the run made taken back, the last one first. Returns the ops that did it.
    public IReadOnlyList<BoardOp> UndoRun(string runId)
    {
        Run? run;
        lock (gate)
            if (!runs.TryGetValue(runId, out run)) return [];
        var done = new List<BoardOp>();
        foreach (string batch in run.Batches().AsEnumerable().Reverse()) done.AddRange(manager.UndoAiBatch(run.BoardId, batch));
        return done;
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) == 1) return;
        manager.Changed -= OnBoardChanged;
        List<Run> running;
        lock (gate) running = [.. active.Values];
        foreach (var run in running) run.Cancel.Cancel();
        try
        {
            Task.WaitAll([.. running.Select(r => (Task)r.Done.Task)], TimeSpan.FromSeconds(3));
        }
        catch (AggregateException)
        {
            // each run logged its own end
        }
    }
}
