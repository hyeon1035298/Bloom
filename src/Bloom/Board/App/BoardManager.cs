using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Board.Core;
using Bloom.Board.Mcp;
using Bloom.Core;

namespace Bloom.Board.App;

/// The boards of this Bloom, without any window: the store, the open sessions, the team chat, the board MCP server (its
/// own pipe, apart from the pc tool's: ADR 0003), the shares and the board AI. Every change to an open board goes through
/// here, one board at a time (its own lock), so an undo, a guest's op and an MCP batch never interleave; what changed is
/// told through the events, raised outside the locks on the caller's thread (the WPF board marshals them itself).
internal sealed partial class BoardManager : IDisposable, IAsyncDisposable
{
    /// Where a deleted board's folder goes (under the boards folder; a name starting with '.' is never listed).
    public const string TrashFolder = ".trash";

    /// MCP batches whose 1-click undo is kept per board; older ones are only on the Ctrl+Z stack.
    public const int MaxAiBatches = 64;

    private readonly object gate = new();
    private readonly Dictionary<string, OpenBoard> open = new(StringComparer.Ordinal);
    private readonly HashSet<string> closing = new(StringComparer.Ordinal); // closing now: never opened again until it is closed
    private readonly BoardManagerOptions options;
    private BoardMcpHost? mcpHost;
    private string? defaultPipe;
    private int disposed;

    public BoardManager(BoardStore store, string actorId, BoardManagerOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentException.ThrowIfNullOrEmpty(actorId);
        Store = store;
        ActorId = actorId;
        this.options = options ?? new BoardManagerOptions();
        McpBackend = new BoardMcpBackend(this, this.options.ImageDownloader, this.options.FrameExporter);
        Ai = new BoardAiCoordinator(this, this.options.AiRunner ?? new ClaudeBoardRunner());
        McpPolicy = new BoardMcpPolicy(McpBackend, this.options.UtcNow) { IsSharedBoard = IsShared, OnBatchApplied = OnMcpBatch, OnUiCall = Ai.OnUiCall };
        Lab = new BoardLabBridge(this, this.options);
        UiSurfaces = new BoardUiSurfaces(this, this.options.ImageDownloader ?? BoardWebImageFetcher.DownloadAsync);
        UiChat = new BoardUiChatStore(this);
        UiEvents = new BoardUiEvents(this);
        UiPrograms = new BoardUiPrograms();
    }

    public BoardStore Store { get; }

    /// This peer's actor id: the author of local ops and of the host's chat messages.
    public string ActorId { get; }

    public BoardMcpBackend McpBackend { get; }

    /// The board MCP's rules; the UI sets its approvers (ApproveDestructive, ApproveLocalAssets).
    public BoardMcpPolicy McpPolicy { get; }

    public BoardAiCoordinator Ai { get; }

    /// 디자인 실험실 ↔ the boards.
    public BoardLabBridge Lab { get; }

    /// Live cards' agent actions: to a board AI turn or an external agent's queue.
    public BoardUiEvents UiEvents { get; }

    /// Agents' programs onto the board's live cards (board_ui).
    public BoardUiSurfaces UiSurfaces { get; }

    /// The board AI's live surfaces in its chat.
    public BoardUiChatStore UiChat { get; }

    /// The library live cards are written against, their sessions and board_ui_library's answer.
    public BoardUiPrograms UiPrograms { get; }

    /// The board MCP's pipe name, the one `Bloom.exe --board-mcp <pipe>` relays to.
    public string McpPipeName => options.McpPipeName ?? (defaultPipe ??= Paths.Pipe(BoardMcpHost.PipeSuffix));

    /// What an AI chat starts as the board MCP relay.
    public string BoardMcpCommand => options.BoardMcpCommand ?? Environment.ProcessPath ?? "Bloom.exe";

    /// An open board changed (any source).
    public event Action<BoardChanged>? Changed;

    /// A team chat message was kept.
    public event Action<BoardChatAppended>? ChatAppended;

    /// The board MCP applied a batch: the notice whose button calls UndoAiBatch.
    public event Action<BoardUndoNotice>? AiBatchApplied;

    /// A board was closed (its window can go).
    public event Action<string>? BoardClosed;

    public IReadOnlyList<BoardIndexEntry> List() => Store.List();

    public IReadOnlyList<string> OpenBoardIds
    {
        get
        {
            lock (gate) return [.. open.Keys];
        }
    }

    public bool IsOpen(string boardId)
    {
        lock (gate) return open.ContainsKey(boardId);
    }

    /// The board is on its way down (CloseAsync waits for its share to stop): nothing can be asked of it any more.
    public bool IsClosing(string boardId)
    {
        lock (gate) return closing.Contains(boardId);
    }

    /// A new, empty board, open.
    public BoardSession Create(string title, string? folder = null)
    {
        lock (gate)
        {
            ThrowIfDisposed();
            var session = Store.CreateBoard(title, ActorId, folder);
            open[session.Id] = new OpenBoard(session);
            return session;
        }
    }

    /// The board's session, opened when it is not yet. Throws KeyNotFoundException for a board the store doesn't list.
    public BoardSession Open(string boardId) => Entry(boardId).Session;

    /// The board as it stands, a fresh copy.
    public BoardDoc Snapshot(string boardId) => Entry(boardId).Session.Snapshot();

    public string BoardDir(string boardId) => Entry(boardId).Session.Dir;

    /// Stops the board's share and AI run and closes its session (board.json is written). While it closes, the board
    /// is not opened again (Entry throws) and what the share or the AI still sends finds it gone (TryEntry).
    public async Task<bool> CloseAsync(string boardId)
    {
        OpenBoard? entry;
        lock (gate)
        {
            if (closing.Contains(boardId) || !open.TryGetValue(boardId, out entry)) return false;
            closing.Add(boardId);
        }
        try
        {
            Ai.StopBoard(boardId);
            await StopShareAsync(boardId).ConfigureAwait(false);
            lock (entry.Gate) entry.Session.Close();
        }
        finally
        {
            lock (gate)
            {
                if (open.TryGetValue(boardId, out var current) && ReferenceEquals(current, entry)) open.Remove(boardId);
                closing.Remove(boardId);
            }
        }
        Raise(BoardClosed, boardId);
        return true;
    }

    /// The user's own ops (made with the session's Ops): applied, logged, on the Ctrl+Z stack, sent to the share.
    public IReadOnlyList<BoardOp> ApplyLocal(string boardId, IReadOnlyList<BoardOp> ops)
    {
        ArgumentNullException.ThrowIfNull(ops);
        var entry = Entry(boardId);
        List<BoardOp> applied;
        lock (entry.Gate) applied = entry.Protect(entry.Session.AppendLocal(ops));
        Publish(boardId, BoardChangeSource.Local, applied, null);
        return applied;
    }

    /// Ctrl+Z: the user's last step taken back. Returns the ops that did it.
    public IReadOnlyList<BoardOp> Undo(string boardId)
    {
        var entry = Entry(boardId);
        List<BoardOp> applied;
        lock (entry.Gate) applied = entry.Protect(entry.Session.Undo());
        Publish(boardId, BoardChangeSource.Undo, applied, null);
        return applied;
    }

    /// Ctrl+Y.
    public IReadOnlyList<BoardOp> Redo(string boardId)
    {
        var entry = Entry(boardId);
        List<BoardOp> applied;
        lock (entry.Gate) applied = entry.Protect(entry.Session.Redo());
        Publish(boardId, BoardChangeSource.Redo, applied, null);
        return applied;
    }

    /// Ops from a guest of the share (or another peer): filtered as BoardSession.AppendOps does, not on the undo stack,
    /// not sent back out (the share relays the guest's envelope). Returns the ops that were new. Only an open board takes
    /// them (KeyNotFoundException otherwise): a guest never opens a closed board again.
    public IReadOnlyList<BoardOp> ApplyRemote(string boardId, IEnumerable<BoardOp> ops, string? origin = null)
    {
        ArgumentNullException.ThrowIfNull(ops);
        var entry = OpenEntry(boardId);
        List<BoardOp> applied;
        lock (entry.Gate) applied = entry.Protect(entry.Session.AppendOps(ops));
        Publish(boardId, BoardChangeSource.Remote, applied, origin);
        return applied;
    }

    /// Whether UndoAiBatch can still take `batchId` back.
    public bool CanUndoAiBatch(string boardId, string batchId)
    {
        if (TryEntry(boardId) is not { } entry) return false;
        lock (entry.Gate) return entry.AiBatches.ContainsKey(batchId);
    }

    /// The notice's [AI 작업 실행 취소]: every change of the MCP batch taken back at once, wherever it sits on the Ctrl+Z
    /// stack, as new ops (a step of their own, so Ctrl+Z brings the batch back). Once only; empty when it is gone.
    public IReadOnlyList<BoardOp> UndoAiBatch(string boardId, string batchId)
    {
        if (TryEntry(boardId) is not { } entry) return [];
        List<BoardOp> applied;
        lock (entry.Gate)
        {
            if (!entry.AiBatches.Remove(batchId, out var inverse)) return [];
            var session = entry.Session;
            string undoBatch = BoardOpFactory.NewBatchId();
            var ops = inverse.Select(t => t with { OpId = BoardOpFactory.NewId(), Hlc = session.Clock.Next(), ActorId = session.ActorId, BatchId = undoBatch }).ToList();
            applied = session.AppendLocal(ops);
        }
        Publish(boardId, BoardChangeSource.Undo, applied, batchId);
        return applied;
    }

    /// The board MCP starts listening on McpPipeName (a second call does nothing).
    public void StartMcp()
    {
        lock (gate)
        {
            ThrowIfDisposed();
            if (mcpHost is not null) return;
            mcpHost = new BoardMcpHost(new BoardMcpHandler(McpPolicy), McpPipeName);
            mcpHost.Start();
        }
    }

    public void StopMcp()
    {
        BoardMcpHost? host;
        lock (gate)
        {
            host = mcpHost;
            mcpHost = null;
        }
        host?.Dispose();
    }

    public bool McpRunning
    {
        get
        {
            lock (gate) return mcpHost is not null;
        }
    }

    /// Ops made inside the board's lock from its current state and applied as one MCP batch (the agent's call): on the
    /// Ctrl+Z stack under `batchId` and kept for UndoAiBatch. `build` throws BoardMcpException before anything changes.
    internal IReadOnlyList<BoardOp> ApplyAiBatch(string boardId, string batchId, Func<BoardSession, IReadOnlyList<BoardOp>> build, BoardSession? expected = null)
    {
        var entry = expected is null ? Entry(boardId) : CurrentEntry(expected);
        List<BoardOp> applied;
        lock (entry.Gate)
        {
            var session = entry.Session;
            if (session.IsClosed) throw new BoardMcpException("The board was closed.");
            var ops = build(session);
            if (ops.Count == 0) return [];
            // the state before the batch: the inverse of the last op goes first. The writers all hold entry.Gate, so the
            // reducer only changes inside it.
            var inverse = new List<BoardOp>();
            foreach (var op in ops) inverse.InsertRange(0, session.Reducer.InverseOf(op));
            applied = session.AppendLocal(ops);
            if (applied.Count > 0) entry.Remember(batchId, inverse);
        }
        Publish(boardId, BoardChangeSource.Ai, applied, batchId);
        return applied;
    }

    /// The host's own bookkeeping ops (the AI task card): applied and sent, never on the user's Ctrl+Z stack. Only on an
    /// open board (KeyNotFoundException otherwise).
    internal IReadOnlyList<BoardOp> ApplySystem(string boardId, IReadOnlyList<BoardOp> ops)
    {
        var entry = OpenEntry(boardId);
        List<BoardOp> applied;
        lock (entry.Gate) applied = entry.Session.AppendOps(ops);
        Publish(boardId, BoardChangeSource.Ai, applied, null);
        return applied;
    }

    /// Reads the board's live state under its lock (opened when it is not).
    internal T Read<T>(string boardId, Func<BoardSession, T> read)
    {
        var entry = Entry(boardId);
        lock (entry.Gate) return read(entry.Session);
    }

    /// Reads an open board's live state under its lock; KeyNotFoundException when it is not open (or closing), so a
    /// share or an AI run that outlives its board never opens it again.
    internal T ReadOpen<T>(string boardId, Func<BoardSession, T> read)
    {
        var entry = OpenEntry(boardId);
        lock (entry.Gate) return read(entry.Session);
    }

    private void OnMcpBatch(BoardUndoNotice notice)
    {
        Ai.Link(notice);
        Raise(AiBatchApplied, notice);
    }

    private void Publish(string boardId, BoardChangeSource source, List<BoardOp> applied, string? origin)
    {
        if (applied.Count == 0) return;
        Raise(Changed, new BoardChanged(boardId, source, applied, origin));
        if (source != BoardChangeSource.Remote) GetShare(boardId)?.PublishOps(applied);
    }

    /// The open board, opened when it is not. Throws ObjectDisposedException for a board that is closing (it is never
    /// opened again meanwhile) and KeyNotFoundException for one the store doesn't list.
    private OpenBoard Entry(string boardId)
    {
        lock (gate)
        {
            ThrowIfDisposed();
            if (closing.Contains(boardId)) throw new ObjectDisposedException(nameof(BoardManager), "The board is closing.");
            if (open.TryGetValue(boardId, out var entry)) return entry;
            if (!BoardStore.IsValidId(boardId) || Store.Find(boardId) is null) throw new KeyNotFoundException("No board with this id is listed.");
            var session = Store.OpenBoard(boardId, ActorId);
            Ai.SettleCards(session); // under this lock: a turn that ends now either is seen here or finds the board open
            entry = new OpenBoard(session);
            open[boardId] = entry;
            return entry;
        }
    }

    /// The board when it is open and not closing; null otherwise (never opens it).
    private OpenBoard? TryEntry(string boardId)
    {
        lock (gate) return !closing.Contains(boardId) && open.TryGetValue(boardId, out var entry) ? entry : null;
    }

    private OpenBoard OpenEntry(string boardId)
    {
        ThrowIfDisposed();
        return TryEntry(boardId) ?? throw new KeyNotFoundException("The board is not open.");
    }

    /// An MCP download belongs to one opening of a board, not the next one with the same id.
    private OpenBoard CurrentEntry(BoardSession source) =>
        TryEntry(source.Id) is { } entry && entry.Session == source ? entry : throw new BoardMcpException("The board was closed.");

    internal void CheckCurrent(BoardSession source) => CurrentEntry(source);

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(Volatile.Read(ref disposed) != 0, this);

    /// Each handler on its own: one that throws is logged and the others still hear of it.
    internal static void Raise<T>(Action<T>? handlers, T value)
    {
        if (handlers is null) return;
        foreach (var handler in handlers.GetInvocationList().Cast<Action<T>>())
        {
            try
            {
                handler(value);
            }
            catch (Exception e)
            {
                Log.Error("board event", e);
            }
        }
    }

    /// How long Dispose waits for the shares to come down; the rest finishes in the background (the boards are closed
    /// before the shares are stopped, so nothing of theirs is left unwritten by then).
    public static readonly TimeSpan DisposeWait = TimeSpan.FromSeconds(5);

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref disposed, 1) == 1) return;
        Ai.Dispose();
        Lab.Dispose();
        StopMcp();
        List<OpenBoard> boards;
        lock (gate)
        {
            boards = [.. open.Values];
            open.Clear(); // a guest's op or an AI run still in flight finds no board from here (TryEntry)
        }
        foreach (var board in boards)
        {
            try
            {
                lock (board.Gate) board.Session.Close();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Log.Error("board close", e); // its ops stay in ops.jsonl and are read again next time
            }
        }
        await StopAllSharesAsync().ConfigureAwait(false);
    }

    /// Blocks at most DisposeWait: a transport that is slow to stop (Tailscale Serve's own timeouts) never holds up the
    /// caller, e.g. Bloom quitting.
    public void Dispose()
    {
        var stopping = DisposeAsync().AsTask();
        try
        {
            if (!stopping.Wait(DisposeWait)) Log.Write("[board] shares still stopping in the background");
        }
        catch (AggregateException e)
        {
            Log.Error("board dispose", e.GetBaseException());
        }
    }

    /// One open board: its session, the lock its writers take, and the inverses of its recent MCP batches.
    private sealed class OpenBoard(BoardSession session)
    {
        private readonly Queue<string> order = new();

        public BoardSession Session { get; } = session;

        public object Gate { get; } = new();

        public Dictionary<string, List<BoardOp>> AiBatches { get; } = new(StringComparer.Ordinal);

        /// A notice bypasses the ordinary stack. Retire the whole shortcut if it could take a later
        /// user or guest edit with it; unrelated batches and normal step-by-step undo stay available.
        public List<BoardOp> Protect(List<BoardOp> edits)
        {
            if (edits.Count == 0 || AiBatches.Count == 0) return edits;
            foreach (var (id, inverse) in AiBatches)
                if (inverse.Exists(back => edits.Exists(edit => BoardUndoStack.Conflicts(back, edit)))) AiBatches.Remove(id);
            return edits;
        }

        /// A later call of the same batch is taken back before the earlier ones.
        public void Remember(string batchId, List<BoardOp> inverse)
        {
            if (AiBatches.TryGetValue(batchId, out var earlier))
            {
                earlier.InsertRange(0, inverse);
                return;
            }
            AiBatches[batchId] = inverse;
            order.Enqueue(batchId);
            while (order.Count > MaxAiBatches) AiBatches.Remove(order.Dequeue());
        }
    }
}
