using System;
using System.Collections.Generic;

namespace Bloom.Board.Core;

/// Ctrl+Z and Ctrl+Y for this peer's own changes. Each step is one batch: the ops of one call, plus later calls with
/// the same BatchId (a drag sends many). Taking a step back applies inverse ops with fresh stamps, so peers see the
/// undo as ordinary new ops and it wins over the change it takes back.
internal sealed class BoardUndoStack
{
    public const int DefaultLimit = 200;

    private readonly List<Step> undo = [];
    private readonly List<Step> redo = [];
    private readonly Hlc clock;
    private readonly string actorId;
    private readonly int limit;

    public BoardUndoStack(Hlc clock, string actorId, int limit = DefaultLimit)
    {
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentException.ThrowIfNullOrEmpty(actorId);
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        this.clock = clock;
        this.actorId = actorId;
        this.limit = limit;
    }

    public bool CanUndo => undo.Count > 0;

    public bool CanRedo => redo.Count > 0;

    /// The BatchId of the step Undo would take back.
    public string? UndoBatchId => undo.Count > 0 ? undo[^1].BatchId : null;

    /// Applies this peer's ops and remembers how to take them back. Returns the ops that were new (to save and send).
    public List<BoardOp> Apply(BoardReducer reducer, IReadOnlyList<BoardOp> ops)
    {
        ArgumentNullException.ThrowIfNull(reducer);
        ArgumentNullException.ThrowIfNull(ops);
        var applied = new List<BoardOp>(ops.Count);
        if (ops.Count == 0) return applied;
        var inverse = new List<BoardOp>();
        foreach (var op in ops)
        {
            List<BoardOp> back = reducer.InverseOf(op);
            if (!reducer.Apply(op, out _, out var accepted)) continue;
            applied.Add(accepted);
            inverse.InsertRange(0, back); // the last change is taken back first
        }
        if (inverse.Count == 0) return applied;
        string? batchId = ops[0].BatchId;
        if (batchId is not null && undo.Count > 0 && undo[^1].BatchId == batchId) undo[^1].Inverse.InsertRange(0, inverse);
        else Push(undo, new Step(batchId, inverse));
        redo.Clear();
        return applied;
    }

    /// Takes back the last step. Returns the ops applied (to save and send); empty when there is nothing to undo.
    public List<BoardOp> Undo(BoardReducer reducer) => Move(reducer, undo, redo);

    /// Does again the last step taken back.
    public List<BoardOp> Redo(BoardReducer reducer) => Move(reducer, redo, undo);

    public void Clear()
    {
        undo.Clear();
        redo.Clear();
    }

    /// A guest's later write must survive both directions, including a run of earlier edits to the same field.
    /// Undoing creation still removes the card itself; redo takes its contents as they stand at removal.
    internal void Supersede(BoardOp write)
    {
        Predicate<BoardOp> replaced = inverse => Conflicts(inverse, write) && (!OpKinds.IsDelete(inverse.Kind) || FieldOf(write) is null);
        // Keep an emptied step: pressing Undo for a superseded edit must not remove the card one step below.
        foreach (var step in undo) step.Inverse.RemoveAll(replaced);
        foreach (var step in redo) step.Inverse.RemoveAll(replaced);
    }

    /// A whole entity and a whole payload each include the fields underneath.
    internal static bool Conflicts(BoardOp inverse, BoardOp write)
    {
        if (inverse.TargetId != write.TargetId) return false;
        string? a = FieldOf(inverse), b = FieldOf(write);
        return a is null || b is null || a == b || Child(a, b) || Child(b, a);

        static bool Child(string field, string parent) =>
            field.Length > parent.Length && field[parent.Length] == '.' && field.StartsWith(parent, StringComparison.Ordinal);
    }

    private static string? FieldOf(BoardOp op) => op.Kind switch
    {
        OpKind.SetTitle => "title",
        OpKind.SetOverview => "overviewMarkdown",
        _ => op.Field,
    };

    private List<BoardOp> Move(BoardReducer reducer, List<Step> from, List<Step> to)
    {
        ArgumentNullException.ThrowIfNull(reducer);
        var done = new List<BoardOp>();
        if (from.Count == 0) return done;
        Step step = from[^1];
        from.RemoveAt(from.Count - 1);
        string batchId = BoardOpFactory.NewBatchId();
        var back = new List<BoardOp>();
        foreach (var template in step.Inverse)
        {
            var op = template with { OpId = BoardOpFactory.NewId(), Hlc = clock.Next(), ActorId = actorId, BatchId = batchId };
            List<BoardOp> again = reducer.InverseOf(op);
            if (!reducer.Apply(op, out _, out var accepted)) continue;
            done.Add(accepted);
            back.InsertRange(0, again);
        }
        if (back.Count > 0) Push(to, new Step(batchId, back));
        return done;
    }

    private void Push(List<Step> stack, Step step)
    {
        stack.Add(step);
        if (stack.Count > limit) stack.RemoveAt(0);
    }

    /// The ops (unstamped) that take a batch back, in the order to apply them.
    private sealed record Step(string? BatchId, List<BoardOp> Inverse);
}
