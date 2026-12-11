using System;
using System.Collections.Generic;
using Bloom.Board.Core;

namespace Bloom.Board.App;

/// A pin comment moved to a new place: dropped on a card it is pinned to that card (and moves with it from then on),
/// dropped on the empty board it is pinned to nothing.
internal static class BoardCommentMove
{
    /// The ops for one move, all in `batchId` (one Ctrl+Z): its place, and its card when that changes.
    public static List<BoardOp> Ops(BoardOpFactory factory, BoardPinComment comment, double x, double y, string? targetItemId, string batchId)
    {
        ArgumentNullException.ThrowIfNull(factory);
        ArgumentNullException.ThrowIfNull(comment);
        var ops = new List<BoardOp>
        {
            factory.SetField(comment.Id, "x", x, batchId),
            factory.SetField(comment.Id, "y", y, batchId),
        };
        if (!string.Equals(comment.TargetItemId, targetItemId, StringComparison.Ordinal))
            ops.Add(factory.SetField(comment.Id, "targetItemId", targetItemId, batchId));
        return ops;
    }
}
