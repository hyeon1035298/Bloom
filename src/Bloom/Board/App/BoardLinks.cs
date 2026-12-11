using System;
using System.Collections.Generic;
using System.Linq;
using Bloom.Board.Core;

namespace Bloom.Board.App;

/// A user's connectors between two cards (LinkStyle.SolidConnector): the ops that draw one or take them away. The AI's
/// dashed source links are not touched here. The caller applies the ops as one batch (one Ctrl+Z).
internal static class BoardLinks
{
    /// The connectors between `a` and `b`, either way round.
    public static IEnumerable<BoardLink> Between(BoardDoc doc, string a, string b)
    {
        ArgumentNullException.ThrowIfNull(doc);
        return doc.Links.Where(l => l.Style == LinkStyle.SolidConnector && ((l.FromId == a && l.ToId == b) || (l.FromId == b && l.ToId == a)));
    }

    public static bool Linked(BoardDoc doc, string a, string b) => Between(doc, a, b).Any();

    /// A connector from `fromId` to `toId`; nothing when they are the same card, either is not a live card, or a
    /// connector already runs between them.
    public static IReadOnlyList<BoardOp> Connect(BoardDoc doc, BoardOpFactory ops, string fromId, string toId, long now, string? batchId = null)
    {
        ArgumentNullException.ThrowIfNull(doc);
        ArgumentNullException.ThrowIfNull(ops);
        if (fromId == toId || !IsLive(doc, fromId) || !IsLive(doc, toId) || Linked(doc, fromId, toId)) return [];
        var link = new BoardLink { Id = BoardOpFactory.NewId(), FromId = fromId, ToId = toId, Style = LinkStyle.SolidConnector, CreatedAt = now };
        return [ops.UpsertLink(link, batchId ?? BoardOpFactory.NewBatchId())];
    }

    /// Every connector between `a` and `b` taken away, either way round.
    public static IReadOnlyList<BoardOp> Disconnect(BoardDoc doc, BoardOpFactory ops, string a, string b, string? batchId = null)
    {
        ArgumentNullException.ThrowIfNull(ops);
        string batch = batchId ?? BoardOpFactory.NewBatchId();
        return Between(doc, a, b).Select(l => ops.Delete(BoardEntityKind.Link, l.Id, batch)).ToList();
    }

    private static bool IsLive(BoardDoc doc, string id) => doc.Items.Any(i => i.Id == id && i.DeletedAt is null);
}
