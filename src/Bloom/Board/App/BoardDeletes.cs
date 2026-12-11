using System;
using System.Collections.Generic;
using Bloom.Board.Core;

namespace Bloom.Board.App;

/// The ops behind the Delete key and the menu's 삭제 for cards and frames, kept apart from the window so the rules
/// stay in one place: pinned cards stay, a card's links go with it, a frame's cards stay on the board.
internal static class BoardDeletes
{
    /// The live, unpinned cards among `ids` deleted with every link that ran to or from them.
    public static List<BoardOp> Cards(BoardDoc doc, BoardOpFactory ops, IEnumerable<string> ids, string batchId)
    {
        ArgumentNullException.ThrowIfNull(doc);
        ArgumentNullException.ThrowIfNull(ops);
        ArgumentNullException.ThrowIfNull(ids);
        var wanted = new HashSet<string>(ids, StringComparer.Ordinal);
        var gone = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<BoardOp>();
        foreach (var item in doc.Items)
            if (wanted.Contains(item.Id) && item.DeletedAt is null && !item.Locked && gone.Add(item.Id)) result.Add(ops.DeleteItem(item.Id, batchId));
        foreach (var link in doc.Links)
            if (gone.Contains(link.FromId) || gone.Contains(link.ToId)) result.Add(ops.Delete(BoardEntityKind.Link, link.Id, batchId));
        return result;
    }

    /// A frame deleted; its cards stay where they are, out of the frame.
    public static List<BoardOp> Frame(BoardDoc doc, BoardOpFactory ops, string frameId, string batchId)
    {
        ArgumentNullException.ThrowIfNull(doc);
        ArgumentNullException.ThrowIfNull(ops);
        var result = new List<BoardOp>();
        foreach (var item in doc.Items)
            if (item.DeletedAt is null && item.FrameId == frameId) result.Add(ops.SetField<string?>(item.Id, "frameId", null, batchId));
        result.Add(ops.Delete(BoardEntityKind.Frame, frameId, batchId));
        return result;
    }
}
