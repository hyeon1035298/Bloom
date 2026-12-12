using System;
using System.Text.Json;
using System.Text.Json.Nodes;
using Bloom.Board.Core;
using Bloom.Board.Mcp;
using Bloom.Board.OpenUi;

namespace Bloom.Board.App;

/// What live cards are checked and drawn against: Bloom's library (BloomBoardLibrary), a session made from a card's or
/// a chat surface's program and stored state, and board_ui_library's answer.
internal sealed class BoardUiPrograms
{
    /// The library every live card is written against.
    public static OpenUiLibrary Library => BloomBoardLibrary.Library;

    /// The program rendered with `state` (a stored ui.state object; anything else counts as none) laid over its defaults.
    public static OpenUiSession Open(string program, JsonElement? state)
    {
        ArgumentNullException.ThrowIfNull(program);
        var stored = state is { ValueKind: JsonValueKind.Object } s ? JsonNode.Parse(s.GetRawText()) as JsonObject : null;
        return OpenUiSession.Open(Library, program, stored, BloomBoardLibrary.Functions);
    }

    /// A card's program and state, rendered.
    public static OpenUiSession Open(BoardUi ui)
    {
        ArgumentNullException.ThrowIfNull(ui);
        return Open(ui.Program, ui.State);
    }

    /// board_ui_library's answer.
    public BoardMcpUiGuide Answer() => BoardMcpUiLibrary.Answer();
}
