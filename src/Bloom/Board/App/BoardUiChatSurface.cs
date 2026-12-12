using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Bloom.Board.A2ui;

namespace Bloom.Board.App;

/// A live surface the board AI put in its chat, as kept in boards\<id>\ai\ui\<surfaceId>.json (this PC only, like
/// ai\chat.jsonl). Once it moved to the board, MovedToItemId names the card it became and the rest is dropped: the
/// card is then the surface's only home.
internal sealed record BoardUiChatSurface
{
    public string SurfaceId { get; init; } = "";

    /// The surface's default catalog; null when its components each name their own.
    public string? CatalogId { get; init; }

    public string Title { get; init; } = "";

    public bool SendDataModel { get; init; }

    /// The A2UI component list (a JSON array); null once moved.
    public JsonElement? Components { get; init; }

    /// The data model (a JSON object), which the user's input on the bubble writes; null once moved.
    public JsonElement? Data { get; init; }

    /// The pictures it may show: original URL → asset file name in the board's assets (BoardUiImages).
    public Dictionary<string, string> Images { get; init; } = [];

    public long CreatedAt { get; init; }

    /// The card the surface became when the user sent it to the board.
    public string? MovedToItemId { get; init; }

    [JsonIgnore]
    public bool Moved => MovedToItemId is not null;

    /// The surface to draw or to apply messages to; null once moved.
    public A2uiSurfaceState? State(A2uiCatalogSet catalogs) =>
        Moved ? null : A2uiSurfaceState.Load(SurfaceId, CatalogId, SendDataModel, Node(Components), Node(Data), catalogs);

    private static JsonNode? Node(JsonElement? value) => value is { } v ? JsonNode.Parse(v.GetRawText()) : null;
}
