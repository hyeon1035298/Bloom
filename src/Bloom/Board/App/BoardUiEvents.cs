using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Board.Core;
using Bloom.Board.Mcp;
using Bloom.Board.OpenUi;
using Bloom.Core;

namespace Bloom.Board.App;

/// Routes the continue_conversation events a live card's buttons send. A card the board AI made (and a surface in its
/// chat) starts a board AI turn with the event as material, at once (no confirmation); while a turn runs on a board,
/// every card there is Running. A card an external agent made queues the event until that agent takes it with
/// board_ui_events; the card is Waiting until then, and HandToBoardAi gives its waiting events to a board AI turn
/// instead when the user asks. The queue lives in memory per open board and goes when the board closes. StateChanged is
/// raised on the thread of the change (a turn's end comes on a background thread): the window marshals it.
internal sealed class BoardUiEvents
{
    /// Events kept per board for agents that never come for them; the oldest go first.
    public const int MaxQueued = 500;

    private readonly BoardManager manager;
    private readonly object gate = new();
    private readonly Dictionary<string, BoardQueue> queues = new(StringComparer.Ordinal); // open board id →

    public BoardUiEvents(BoardManager manager)
    {
        ArgumentNullException.ThrowIfNull(manager);
        this.manager = manager;
        manager.BoardClosed += Drop;
        manager.Ai.RunChanged += OnRunChanged;
    }

    /// A card's action state changed: board id, item id.
    public event Action<string, string>? StateChanged;

    /// One event from a live card on an open board. Only continue_conversation goes to an agent (open_url is the view's
    /// own); nothing happens for a card that is not a live card of an open board.
    public void Send(string boardId, string itemId, OpenUiEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (e.Type != OpenUiEvent.ContinueConversation || Queued(boardId, itemId, e) is not { } entry) return;
        if (entry.Agent == BoardUi.AgentBoard)
        {
            StartTurn(boardId, [entry], [itemId]);
            return;
        }
        Enqueue(boardId, entry);
        Raise(boardId, itemId);
    }

    /// An event from a surface in the board AI's chat: a board AI turn, as a card's.
    public void SendFromChat(string boardId, string surfaceId, OpenUiEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (e.Type != OpenUiEvent.ContinueConversation || manager.UiChat.Find(boardId, surfaceId) is not { Moved: false } surface) return;
        StartTurn(boardId, [new QueuedEvent(null, surface.SurfaceId, BoardUi.AgentBoard, e)], []);
    }

    /// Where the card's agent action stands.
    public BoardUiActionState StateOf(string boardId, string itemId)
    {
        if (manager.Ai.ActiveOn(boardId) is not null) return BoardUiActionState.Running;
        lock (gate)
            return queues.TryGetValue(boardId, out var queue) && queue.Items.Exists(m => m.ItemId == itemId) ? BoardUiActionState.Waiting : BoardUiActionState.None;
    }

    /// Where the agent buttons of the board AI's chat surfaces stand (Running while a turn runs on the board).
    public BoardUiActionState ChatStateOf(string boardId) => manager.Ai.ActiveOn(boardId) is not null ? BoardUiActionState.Running : BoardUiActionState.None;

    /// Hands an external agent's waiting events on this card to the board AI instead: they leave the queue and start a
    /// turn. Nothing happens while a turn runs or when nothing waits.
    public void HandToBoardAi(string boardId, string itemId)
    {
        if (manager.Ai.ActiveOn(boardId) is not null) return;
        List<QueuedEvent> taken;
        lock (gate)
        {
            if (!queues.TryGetValue(boardId, out var queue)) return;
            taken = queue.Items.FindAll(m => m.ItemId == itemId);
            queue.Items.RemoveAll(taken.Contains);
        }
        if (taken.Count == 0) return;
        if (!StartTurn(boardId, taken, [itemId]))
        {
            lock (gate)
                if (queues.TryGetValue(boardId, out var queue)) queue.Items.InsertRange(0, taken);
        }
        Raise(boardId, itemId);
    }

    /// board_ui_events: the board's queued events (of `surfaceId` only, when given), taken off the queue; with none,
    /// waits up to `wait` for the first. A board with no open session has no queue.
    internal async Task<BoardMcpUiEvents> TakeAsync(string boardId, string? surfaceId, TimeSpan wait, CancellationToken ct)
    {
        long deadline = Environment.TickCount64 + (long)wait.TotalMilliseconds;
        while (true)
        {
            Task signal;
            List<QueuedEvent> taken;
            lock (gate)
            {
                if (!manager.IsOpen(boardId)) return new BoardMcpUiEvents(false, []);
                var queue = QueueOf(boardId);
                taken = queue.Items.FindAll(m => surfaceId is null || m.SurfaceId == surfaceId);
                queue.Items.RemoveAll(taken.Contains);
                signal = queue.Signal.Task;
            }
            long left = deadline - Environment.TickCount64;
            if (taken.Count > 0 || left <= 0)
            {
                foreach (string itemId in taken.Select(m => m.ItemId).OfType<string>().Distinct(StringComparer.Ordinal)) Raise(boardId, itemId);
                return new BoardMcpUiEvents(true, taken.Select(Answer).ToList());
            }
            using (var timer = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                await Task.WhenAny(signal, Task.Delay(TimeSpan.FromMilliseconds(left), timer.Token)).ConfigureAwait(false);
                timer.Cancel(); // an event came first: the timer goes now, not at the deadline
            }
            ct.ThrowIfCancellationRequested();
        }
    }

    /// An event as board_ui_events hands it over: its surface and card, then the event's own fields.
    private static JsonObject Answer(QueuedEvent m)
    {
        var json = new JsonObject { ["surfaceId"] = m.SurfaceId, ["itemId"] = m.ItemId };
        foreach (var (key, value) in m.Event.ToJson()) json[key] = value?.DeepClone();
        return json;
    }

    /// The event as it waits, with what the card is now (its surface, its maker); null when the item is not a live card
    /// of an open board.
    private QueuedEvent? Queued(string boardId, string itemId, OpenUiEvent e)
    {
        try
        {
            return manager.ReadOpen(boardId, s => s.Reducer.FindItem(itemId) is { DeletedAt: null, Ui: { } ui }
                ? new QueuedEvent(itemId, ui.SurfaceId, ui.Agent, e)
                : null);
        }
        catch (Exception ex) when (ex is KeyNotFoundException or ObjectDisposedException)
        {
            return null;
        }
    }

    private void Enqueue(string boardId, QueuedEvent entry)
    {
        lock (gate)
        {
            if (!manager.IsOpen(boardId)) return;
            var queue = QueueOf(boardId);
            queue.Items.Add(entry);
            if (queue.Items.Count > MaxQueued) queue.Items.RemoveRange(0, queue.Items.Count - MaxQueued);
            queue.Wake();
        }
    }

    private BoardQueue QueueOf(string boardId)
    {
        if (!queues.TryGetValue(boardId, out var queue)) queues[boardId] = queue = new BoardQueue();
        return queue;
    }

    /// A board AI turn on the events: their material in the prompt, the last one's humanFriendlyMessage shown in the AI
    /// chat as the user's own words. False when it could not start (a turn runs already).
    private bool StartTurn(string boardId, List<QueuedEvent> events, IReadOnlyList<string> sources)
    {
        var material = new JsonArray();
        foreach (var m in events)
        {
            var entry = new JsonObject { ["surfaceId"] = m.SurfaceId };
            if (m.ItemId is not null) entry["itemId"] = m.ItemId;
            else entry["where"] = BoardMcpUiCall.TargetChat;
            entry["event"] = m.Event.ToJson();
            // the turn is a new process: a patch needs the program it changes
            if (ProgramOf(boardId, m) is { } program) entry["program"] = program;
            material.Add(entry);
        }
        try
        {
            manager.Ai.Start(boardId, BoardAiCoordinator.BuildActionPrompt(material), sources, events[^1].Event.HumanFriendlyMessage);
            return true;
        }
        catch (InvalidOperationException)
        {
            return false; // a turn runs on this board already: its buttons are locked meanwhile
        }
        catch (Exception e) when (e is KeyNotFoundException or ObjectDisposedException or IOException or UnauthorizedAccessException)
        {
            Log.Error("board ui action", e);
            return false;
        }
    }

    /// The program of the event's card or chat surface as it is now; null when it is gone.
    private string? ProgramOf(string boardId, QueuedEvent m)
    {
        if (m.ItemId is null) return manager.UiChat.Find(boardId, m.SurfaceId)?.Program;
        try
        {
            return manager.ReadOpen(boardId, s => s.Reducer.FindItem(m.ItemId) is { DeletedAt: null, Ui: { } ui } ? ui.Program : null);
        }
        catch (Exception e) when (e is KeyNotFoundException or ObjectDisposedException)
        {
            return null;
        }
    }

    /// A turn started or ended: every live card on its board changes between Running and its own state.
    private void OnRunChanged(BoardAiRunInfo info)
    {
        List<string> cards;
        try
        {
            cards = manager.ReadOpen(info.BoardId, s => s.Snapshot().Items.Where(i => i.DeletedAt is null && i.Kind == BoardItemKind.Ui).Select(i => i.Id).ToList());
        }
        catch (Exception e) when (e is KeyNotFoundException or ObjectDisposedException)
        {
            return;
        }
        foreach (string id in cards) Raise(info.BoardId, id);
    }

    /// The board closed: its queue goes, and a board_ui_events still waiting on it returns.
    private void Drop(string boardId)
    {
        lock (gate)
        {
            if (queues.Remove(boardId, out var queue)) queue.Wake();
        }
    }

    private void Raise(string boardId, string itemId)
    {
        if (StateChanged is not { } handlers) return;
        foreach (var handler in handlers.GetInvocationList().Cast<Action<string, string>>())
        {
            try
            {
                handler(boardId, itemId);
            }
            catch (Exception e)
            {
                Log.Error("board ui state", e);
            }
        }
    }

    /// One waiting event: the card it came from (null for a chat surface), its surface, its maker, and the event.
    private sealed record QueuedEvent(string? ItemId, string SurfaceId, string Agent, OpenUiEvent Event);

    /// One open board's waiting events, and the signal board_ui_events waits on (replaced each time it fires).
    private sealed class BoardQueue
    {
        public List<QueuedEvent> Items { get; } = [];

        public TaskCompletionSource Signal { get; private set; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Wake()
        {
            var fired = Signal;
            Signal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            fired.TrySetResult();
        }
    }
}
