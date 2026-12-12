using System.Collections.Generic;
using System.Text.Json;

namespace Bloom.Board.Core;

/// A live card: an A2UI surface an agent placed on the board. Components and Data are each kept as one JSON value, so
/// the reducer stores each as one field ("ui.components", "ui.data": a dotted field is never split further), one
/// SetField replaces the whole value, the last writer wins per field and undo puts back the exact earlier value.
internal sealed class BoardUi
{
    /// Who made the surface: the board's own AI.
    public const string AgentBoard = "board";

    /// Who made the surface: an agent connected through the board MCP.
    public const string AgentExternal = "external";

    /// The A2UI surface id the agent addresses the card by; a copy of the card gets a new one.
    public string SurfaceId { get; set; } = "";

    /// The catalog the surface's components come from.
    public string CatalogId { get; set; } = "";

    /// Shown in the card's header.
    public string Title { get; set; } = "";

    /// The A2UI component list (a JSON array), written by the agent only.
    public JsonElement Components { get; set; } = BoardJson.EmptyArray;

    /// The surface's data model (a JSON object), written by the user's input and by the agent.
    public JsonElement Data { get; set; } = BoardJson.EmptyObject;

    /// The agent asked for the data model to come along with its actions.
    public bool SendDataModel { get; set; }

    /// AgentBoard or AgentExternal.
    public string Agent { get; set; } = AgentBoard;

    /// Each picture the surface uses: its original URL → the asset file it was saved as (assets\<sha256>.<ext>). The
    /// renderer shows only the pictures listed here.
    public Dictionary<string, string> Images { get; set; } = [];
}
