using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Bloom.Board.Core;

/// What an op does.
[JsonConverter(typeof(JsonStringEnumConverter<OpKind>))]
internal enum OpKind
{
    UpsertItem,
    SetField,
    DeleteItem,
    UpsertFrame,
    DeleteFrame,
    UpsertStroke,
    DeleteStroke,
    UpsertStamp,
    DeleteStamp,
    UpsertComment,
    DeleteComment,
    UpsertLink,
    DeleteLink,
    SetOverview,
    SetTitle,
}

/// One change to a board, one line of ops.jsonl. Field-level last-writer-wins: every field an op writes keeps the
/// value of the op with the greatest (Hlc, ActorId). Upsert ops carry the whole entity in Value; SetField one field
/// ("x", or a payload's own field such as "sticky.text"); SetTitle and SetOverview a string. BatchId groups the ops
/// one Ctrl+Z takes back.
internal sealed record BoardOp(string OpId, long Hlc, string ActorId, string? BatchId, string TargetId, OpKind Kind, string? Field, JsonElement? Value)
{
    /// Has what every op needs; ops read from a file or a peer that don't are dropped.
    [JsonIgnore]
    public bool IsWellFormed =>
        !string.IsNullOrEmpty(OpId) && !string.IsNullOrEmpty(ActorId) && !string.IsNullOrEmpty(TargetId)
        && Hlc >= 0 && Hlc <= Core.Hlc.MaxValue && Enum.IsDefined(Kind);
}

/// How op kinds map to the kinds of entity they act on.
internal static class OpKinds
{
    public static BoardEntityKind EntityOf(OpKind kind) => kind switch
    {
        OpKind.UpsertItem or OpKind.DeleteItem => BoardEntityKind.Item,
        OpKind.UpsertFrame or OpKind.DeleteFrame => BoardEntityKind.Frame,
        OpKind.UpsertStroke or OpKind.DeleteStroke => BoardEntityKind.Stroke,
        OpKind.UpsertStamp or OpKind.DeleteStamp => BoardEntityKind.Stamp,
        OpKind.UpsertComment or OpKind.DeleteComment => BoardEntityKind.Comment,
        OpKind.UpsertLink or OpKind.DeleteLink => BoardEntityKind.Link,
        OpKind.SetOverview or OpKind.SetTitle => BoardEntityKind.Meta,
        _ => BoardEntityKind.Unknown,
    };

    public static bool IsUpsert(OpKind kind) =>
        kind is OpKind.UpsertItem or OpKind.UpsertFrame or OpKind.UpsertStroke or OpKind.UpsertStamp or OpKind.UpsertComment or OpKind.UpsertLink;

    public static bool IsDelete(OpKind kind) =>
        kind is OpKind.DeleteItem or OpKind.DeleteFrame or OpKind.DeleteStroke or OpKind.DeleteStamp or OpKind.DeleteComment or OpKind.DeleteLink;

    public static OpKind UpsertOf(BoardEntityKind kind) => kind switch
    {
        BoardEntityKind.Item => OpKind.UpsertItem,
        BoardEntityKind.Frame => OpKind.UpsertFrame,
        BoardEntityKind.Stroke => OpKind.UpsertStroke,
        BoardEntityKind.Stamp => OpKind.UpsertStamp,
        BoardEntityKind.Comment => OpKind.UpsertComment,
        BoardEntityKind.Link => OpKind.UpsertLink,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "no upsert for this kind"),
    };

    public static OpKind DeleteOf(BoardEntityKind kind) => kind switch
    {
        BoardEntityKind.Item => OpKind.DeleteItem,
        BoardEntityKind.Frame => OpKind.DeleteFrame,
        BoardEntityKind.Stroke => OpKind.DeleteStroke,
        BoardEntityKind.Stamp => OpKind.DeleteStamp,
        BoardEntityKind.Comment => OpKind.DeleteComment,
        BoardEntityKind.Link => OpKind.DeleteLink,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "no delete for this kind"),
    };
}
