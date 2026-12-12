using System.Collections.Generic;
using System.Text.Json;

namespace Bloom.Board.Core;

/// A live card: an OpenUI Lang program an agent placed on the board, and what its users filled in. Program and State are
/// each kept as one value, so the reducer stores each as one field ("ui.program", "ui.state": a dotted field is never
/// split further), one SetField replaces the whole value, the last writer wins per field and undo puts back the exact
/// earlier value. The defaults the program declares are never stored: a renderer reads them from the program and lays
/// State over them.
internal sealed class BoardUi
{
    /// Who made the surface: the board's own AI.
    public const string AgentBoard = "board";

    /// Who made the surface: an agent connected through the board MCP.
    public const string AgentExternal = "external";

    /// The surface id the agent addresses the card by; a copy of the card gets a new one.
    public string SurfaceId { get; set; } = "";

    /// The library the program is written against, as "name@version" (BloomBoardLibrary.Id).
    public string Library { get; set; } = "";

    /// Shown in the card's header.
    public string Title { get; set; } = "";

    /// The whole program text (a patch is merged by the host before it is stored), written by the agent only.
    public string Program { get; set; } = "";

    /// The values that differ from the program's defaults (a JSON object of `$name` state and form fields, the shape
    /// OpenUiSession.PersistableState writes), written by the user's input and by the agent.
    public JsonElement State { get; set; } = BoardJson.EmptyObject;

    /// AgentBoard or AgentExternal.
    public string Agent { get; set; } = AgentBoard;

    /// Each picture the surface uses: its original URL → the asset file it was saved as (assets\<sha256>.<ext>). The
    /// renderer shows only the pictures listed here.
    public Dictionary<string, string> Images { get; set; } = [];
}
