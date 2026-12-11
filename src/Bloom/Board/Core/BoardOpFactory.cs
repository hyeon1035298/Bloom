using System;
using System.Text.Json;

namespace Bloom.Board.Core;

/// Makes this peer's ops: a fresh OpId, the next stamp of its clock and its actor id on each.
internal sealed class BoardOpFactory
{
    private readonly Hlc clock;

    public BoardOpFactory(Hlc clock, string actorId)
    {
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentException.ThrowIfNullOrEmpty(actorId);
        this.clock = clock;
        ActorId = actorId;
    }

    public string ActorId { get; }

    public static string NewId() => Guid.NewGuid().ToString("N");

    /// A new id for ops one Ctrl+Z should take back together.
    public static string NewBatchId() => NewId();

    public BoardOp UpsertItem(BoardItem item, string? batchId = null) => Make(OpKind.UpsertItem, item.Id, null, BoardJson.ToElement(item), batchId);

    public BoardOp UpsertFrame(BoardFrame frame, string? batchId = null) => Make(OpKind.UpsertFrame, frame.Id, null, BoardJson.ToElement(frame), batchId);

    public BoardOp UpsertStroke(BoardStroke stroke, string? batchId = null) => Make(OpKind.UpsertStroke, stroke.Id, null, BoardJson.ToElement(stroke), batchId);

    public BoardOp UpsertStamp(BoardStamp stamp, string? batchId = null) => Make(OpKind.UpsertStamp, stamp.Id, null, BoardJson.ToElement(stamp), batchId);

    public BoardOp UpsertComment(BoardPinComment comment, string? batchId = null) => Make(OpKind.UpsertComment, comment.Id, null, BoardJson.ToElement(comment), batchId);

    public BoardOp UpsertLink(BoardLink link, string? batchId = null) => Make(OpKind.UpsertLink, link.Id, null, BoardJson.ToElement(link), batchId);

    /// One field of an entity: a top-level one ("x", "locked") or a payload's own ("sticky.text"). Use the JSON
    /// (camelCase) names. BoardReducer.MetaTarget as the target sets one of the board's own fields.
    public BoardOp SetField<T>(string targetId, string field, T value, string? batchId = null) => Make(OpKind.SetField, targetId, field, BoardJson.ToElement(value), batchId);

    public BoardOp Delete(BoardEntityKind kind, string id, string? batchId = null) => Make(OpKinds.DeleteOf(kind), id, null, null, batchId);

    public BoardOp DeleteItem(string id, string? batchId = null) => Delete(BoardEntityKind.Item, id, batchId);

    public BoardOp SetTitle(string title, string? batchId = null) => Make(OpKind.SetTitle, BoardReducer.MetaTarget, null, BoardJson.ToElement(title), batchId);

    public BoardOp SetOverview(string markdown, string? batchId = null) => Make(OpKind.SetOverview, BoardReducer.MetaTarget, null, BoardJson.ToElement(markdown), batchId);

    private BoardOp Make(OpKind kind, string targetId, string? field, JsonElement? value, string? batchId)
    {
        ArgumentException.ThrowIfNullOrEmpty(targetId);
        return new BoardOp(NewId(), clock.Next(), ActorId, batchId, targetId, kind, field, value);
    }
}
