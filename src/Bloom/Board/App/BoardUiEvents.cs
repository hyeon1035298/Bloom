using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Board.A2ui;
using Bloom.Board.Core;
using Bloom.Board.Mcp;
using Bloom.Core;

namespace Bloom.Board.App;

/// Routes what a live card's agent buttons send. A card the board AI made (and a surface in its chat) starts a board AI
/// turn with the action as material, at once (no confirmation); while a turn runs on a board, every card there is
/// Running. A card an external agent made queues the action (and any error message) until that agent takes it with
/// board_ui_events; the card is Waiting until then, and HandToBoardAi gives its waiting actions to a board AI turn
/// instead when the user asks. The queue lives in memory per open board and goes when the board closes. StateChanged is
/// raised on the thread of the change (a turn's end comes on a background thread): the window marshals it.
internal sealed class BoardUiEvents
{
    /// Messages kept per board for agents that never come for them; the oldest go first.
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

    /// One A2UI message from a live card on an open board: an `action` (A2uiNodeAction.ToMessage) or an `error`. Nothing
    /// happens for a card that is not a live card of an open board.
    public void Send(string boardId, string itemId, JsonObject action)
    {
        ArgumentNullException.ThrowIfNull(action);
        bool isAction = IsAction(action);
        if (!isAction && action["error"] is not JsonObject) throw new ArgumentException("not an A2UI action or error message", nameof(action));
        if (Queued(boardId, itemId, action, isAction) is not { } entry) return;
        if (entry.Agent == BoardUi.AgentBoard)
        {
            if (isAction) StartTurn(boardId, [entry], [itemId]);
            return;
        }
        Enqueue(boardId, entry);
        Raise(boardId, itemId);
    }

    /// An action from a surface in the board AI's chat: a board AI turn, as a card's.
    public void SendFromChat(string boardId, string surfaceId, JsonObject action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (!IsAction(action) || manager.UiChat.Find(boardId, surfaceId) is not { Moved: false } surface) return;
        var data = surface.SendDataModel && surface.Data is { } d ? JsonNode.Parse(d.GetRawText()) as JsonObject : null;
        StartTurn(boardId, [new QueuedMessage(null, surface.SurfaceId, BoardUi.AgentBoard, action.DeepClone().AsObject(), data, true)], []);
    }

    /// Where the card's agent action stands.
    public BoardUiActionState StateOf(string boardId, string itemId)
    {
        if (manager.Ai.ActiveOn(boardId) is not null) return BoardUiActionState.Running;
        lock (gate)
            return queues.TryGetValue(boardId, out var queue) && queue.Items.Exists(m => m.IsAction && m.ItemId == itemId) ? BoardUiActionState.Waiting : BoardUiActionState.None;
    }

    /// Where the agent buttons of the board AI's chat surfaces stand (Running while a turn runs on the board).
    public BoardUiActionState ChatStateOf(string boardId) => manager.Ai.ActiveOn(boardId) is not null ? BoardUiActionState.Running : BoardUiActionState.None;

    /// Hands an external agent's waiting actions on this card to the board AI instead: they leave the queue and start a
    /// turn. Nothing happens while a turn runs or when nothing waits.
    public void HandToBoardAi(string boardId, string itemId)
    {
        if (manager.Ai.ActiveOn(boardId) is not null) return;
        List<QueuedMessage> taken;
        lock (gate)
        {
            if (!queues.TryGetValue(boardId, out var queue)) return;
            taken = queue.Items.FindAll(m => m.IsAction && m.ItemId == itemId);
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

    /// board_ui_events: the board's queued messages (of `surfaceId` only, when given), taken off the queue; with none,
    /// waits up to `wait` for the first. A board with no open session has no queue.
    internal async Task<BoardMcpUiEvents> TakeAsync(string boardId, string? surfaceId, TimeSpan wait, CancellationToken ct)
    {
        long deadline = Environment.TickCount64 + (long)wait.TotalMilliseconds;
        while (true)
        {
            Task signal;
            List<QueuedMessage> taken;
            lock (gate)
            {
                if (!manager.IsOpen(boardId)) return new BoardMcpUiEvents([], null, false);
                var queue = QueueOf(boardId);
                taken = queue.Items.FindAll(m => surfaceId is null || m.SurfaceId == surfaceId);
                queue.Items.RemoveAll(taken.Contains);
                signal = queue.Signal.Task;
            }
            long left = deadline - Environment.TickCount64;
            if (taken.Count > 0 || left <= 0)
            {
                foreach (string itemId in taken.Select(m => m.ItemId).OfType<string>().Distinct(StringComparer.Ordinal)) Raise(boardId, itemId);
                return Answer(taken);
            }
            using (var timer = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                await Task.WhenAny(signal, Task.Delay(TimeSpan.FromMilliseconds(left), timer.Token)).ConfigureAwait(false);
                timer.Cancel(); // a message came first: the timer goes now, not at the deadline
            }
            ct.ThrowIfCancellationRequested();
        }
    }

    /// The messages as A2UI sends them, and the data models that came with them (the last one per surface).
    private static BoardMcpUiEvents Answer(List<QueuedMessage> taken)
    {
        var surfaces = new JsonObject();
        foreach (var m in taken)
        {
            if (m.Data is not null) surfaces[m.SurfaceId] = m.Data.DeepClone();
        }
        var data = surfaces.Count > 0 ? new JsonObject { ["version"] = A2uiLimits.ProtocolVersion, ["surfaces"] = surfaces } : null;
        return new BoardMcpUiEvents(taken.Select(m => m.Message).ToList(), data, true);
    }

    private static bool IsAction(JsonObject message) => message["action"] is JsonObject;

    /// The message as it waits, with what the card is now (its surface, its maker, its data model when it sends one);
    /// null when the item is not a live card of an open board.
    private QueuedMessage? Queued(string boardId, string itemId, JsonObject message, bool isAction)
    {
        try
        {
            return manager.ReadOpen(boardId, s => s.Reducer.FindItem(itemId) is { DeletedAt: null, Ui: { } ui }
                ? new QueuedMessage(itemId, ui.SurfaceId, ui.Agent, message.DeepClone().AsObject(), ui.SendDataModel ? JsonNode.Parse(ui.Data.GetRawText()) as JsonObject : null, isAction)
                : null);
        }
        catch (Exception e) when (e is KeyNotFoundException or ObjectDisposedException)
        {
            return null;
        }
    }

    private void Enqueue(string boardId, QueuedMessage entry)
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

    /// A board AI turn on the actions: their material in the prompt, the last one's userMessage (else its name) shown in
    /// the AI chat as the user's own words. False when it could not start (a turn runs already).
    private bool StartTurn(string boardId, List<QueuedMessage> actions, IReadOnlyList<string> sources)
    {
        var material = new JsonArray();
        foreach (var m in actions)
        {
            var entry = new JsonObject { ["surfaceId"] = m.SurfaceId, ["action"] = m.Message["action"]?.DeepClone() };
            if (m.ItemId is not null) entry["itemId"] = m.ItemId;
            else entry["where"] = BoardMcpUiCall.TargetChat;
            if (m.Data is not null) entry["dataModel"] = m.Data.DeepClone();
            material.Add(entry);
        }
        var last = actions[^1].Message["action"];
        string shown = A2uiJson.AsString(last?["userMessage"]) is { Length: > 0 } said ? said : A2uiJson.AsString(last?["name"]) ?? "";
        try
        {
            manager.Ai.Start(boardId, BoardAiCoordinator.BuildActionPrompt(material), sources, shown);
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

    /// One waiting message: the card it came from (null for a chat surface), its surface, its maker, the message and the
    /// data model it carried.
    private sealed record QueuedMessage(string? ItemId, string SurfaceId, string Agent, JsonObject Message, JsonObject? Data, bool IsAction);

    /// One open board's waiting messages, and the signal board_ui_events waits on (replaced each time it fires).
    private sealed class BoardQueue
    {
        public List<QueuedMessage> Items { get; } = [];

        public TaskCompletionSource Signal { get; private set; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Wake()
        {
            var fired = Signal;
            Signal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            fired.TrySetResult();
        }
    }
}
