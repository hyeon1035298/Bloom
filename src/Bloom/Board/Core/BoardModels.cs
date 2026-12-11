using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Bloom.Board.Core;

/// What an op's target is: the board itself, a card, or one of the things drawn or placed on the board.
[JsonConverter(typeof(JsonStringEnumConverter<BoardEntityKind>))]
internal enum BoardEntityKind
{
    Unknown,
    Meta,
    Item,
    Frame,
    Stroke,
    Stamp,
    Comment,
    Link,
}

/// What every entity on a board has; lists are kept in (CreatedAt, Id) order.
internal interface IBoardEntity
{
    string Id { get; }

    long CreatedAt { get; }
}

/// A board as board.json holds it: the folded state plus the stamps (Clocks) later ops are weighed against.
/// Times are Unix milliseconds.
internal sealed class BoardDoc
{
    public const int CurrentVersion = 1;

    public int Version { get; set; } = CurrentVersion;

    public BoardMeta Meta { get; set; } = new();

    /// Cards, deleted ones included (DeletedAt set) so an undo or a late op can bring them back.
    public List<BoardItem> Items { get; set; } = [];

    public List<BoardFrame> Frames { get; set; } = [];

    public List<BoardStroke> Strokes { get; set; } = [];

    public List<BoardStamp> Stamps { get; set; } = [];

    public List<BoardPinComment> Comments { get; set; } = [];

    public List<BoardLink> Links { get; set; } = [];

    /// Per target id: the (Hlc, ActorId) of each field's last write, and the values of targets not in the lists above.
    public Dictionary<string, BoardClock> Clocks { get; set; } = new();
}

/// The board's own fields.
internal sealed class BoardMeta
{
    public string Id { get; set; } = "";

    public string Title { get; set; } = "";

    public long CreatedAt { get; set; }

    public long UpdatedAt { get; set; }

    /// The 문서 보기 overview, Markdown.
    public string OverviewMarkdown { get; set; } = "";

    /// A file on this PC the board was made from or saves to. Host only: never shared.
    public string? DefaultFilePath { get; set; }

    public BoardShareConfig? ShareConfig { get; set; }
}

/// How the board is shared when the host turns sharing on.
internal sealed class BoardShareConfig
{
    public bool Enabled { get; set; }

    /// The tunnel kind ("quick-tunnel", "tailscale"); null until chosen.
    public string? Provider { get; set; }

    /// Guests wait until the host lets them in.
    public bool WaitingRoom { get; set; } = true;

    /// Guests may edit, not only look and comment.
    public bool AllowEdit { get; set; }
}

/// One line of boards\index.json: enough to list and find a board without opening it.
internal sealed class BoardIndexEntry
{
    public string Id { get; set; } = "";

    public string Title { get; set; } = "";

    public long UpdatedAt { get; set; }

    /// Cards not deleted.
    public int ItemCount { get; set; }

    /// The folder the board lives in when it is not boards\<id> (a folder the user picked).
    public string? LinkedPath { get; set; }
}

/// The reducer's stamps for one target.
internal sealed class BoardClock
{
    public BoardEntityKind Kind { get; set; }

    /// Field name ("x", "sticky.text", "$deleted") to the stamp of its last write.
    public Dictionary<string, FieldStamp> Fields { get; set; } = new();

    /// The field values of a target the lists don't show (deleted, or only partly arrived), so a later op still
    /// weighs against them; null when the target is in the lists.
    public Dictionary<string, JsonElement>? Hidden { get; set; }

    /// Unknown future fields written onto a shown target, kept across snapshot compaction so mixed-version peers converge.
    public Dictionary<string, JsonElement>? Extra { get; set; }
}

/// The stamp of a field's last write.
internal readonly record struct FieldStamp
{
    public FieldStamp(long hlc, string actorId)
    {
        Hlc = hlc;
        ActorId = actorId;
    }

    [JsonPropertyName("h")]
    public long Hlc { get; init; }

    [JsonPropertyName("a")]
    public string ActorId { get; init; }

    /// Before any write: loses to every stamp.
    public static FieldStamp Zero => new(0, "");
}
