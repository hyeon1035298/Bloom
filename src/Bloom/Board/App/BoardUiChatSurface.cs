using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Bloom.Board.App;

/// A live surface the board AI put in its chat, as kept in boards\<id>\ai\ui\<surfaceId>.json (this PC only, like
/// ai\chat.jsonl). Once it moved to the board, MovedToItemId names the card it became and the rest is dropped: the
/// card is then the surface's only home.
internal sealed record BoardUiChatSurface
{
    public string SurfaceId { get; init; } = "";

    /// The library the program is written against (BloomBoardLibrary.Id).
    public string Library { get; init; } = "";

    public string Title { get; init; } = "";

    /// The whole program text; null once moved.
    public string? Program { get; init; }

    /// The values that differ from the program's defaults (a JSON object), which the user's input on the bubble writes;
    /// null once moved.
    public JsonElement? State { get; init; }

    /// The pictures it may show: original URL → asset file name in the board's assets (BoardUiImages).
    public Dictionary<string, string> Images { get; init; } = [];

    public long CreatedAt { get; init; }

    /// The card the surface became when the user sent it to the board.
    public string? MovedToItemId { get; init; }

    [JsonIgnore]
    public bool Moved => MovedToItemId is not null;
}
