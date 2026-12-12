using System;
using System.Text.Json;
using Bloom.Board.A2ui;
using Bloom.Board.Mcp;

namespace Bloom.Board.App;

/// The parsed catalogs board_ui checks agents' messages against, and board_ui_catalog's answer: parsed once and kept
/// while any board is open, dropped when the last one closes, so nothing of them stays with no board open. A call made
/// while none is open gets a fresh copy nobody keeps. A2uiCatalog.Load walks a catalog whole (every $ref is checked), so
/// the kept set is only read afterwards and MCP calls on several connections share it.
internal sealed class BoardUiCatalogs
{
    private readonly BoardManager manager;
    private readonly object gate = new();
    private A2uiCatalogSet? set;
    private JsonElement? answer;

    public BoardUiCatalogs(BoardManager manager)
    {
        ArgumentNullException.ThrowIfNull(manager);
        this.manager = manager;
        manager.BoardClosed += OnBoardClosed;
    }

    /// Whether anything parsed is kept now.
    public bool Kept
    {
        get
        {
            lock (gate) return set is not null || answer is not null;
        }
    }

    /// The basic catalog and the board catalog, parsed.
    public A2uiCatalogSet Set()
    {
        lock (gate)
        {
            if (set is { } kept) return kept;
            var fresh = A2uiCatalogSet.BuiltIn();
            if (AnyOpen()) set = fresh;
            return fresh;
        }
    }

    /// board_ui_catalog's answer (BoardMcpUiCatalog.Build).
    public JsonElement Answer()
    {
        lock (gate)
        {
            if (answer is { } kept) return kept;
            var fresh = BoardMcpUiCatalog.Build(Set());
            if (AnyOpen()) answer = fresh;
            return fresh;
        }
    }

    // checked under the gate: a board that closes meanwhile raises BoardClosed after it left the open list, and that
    // handler waits for the gate, so what is kept here is always dropped with the last board
    private bool AnyOpen() => manager.OpenBoardIds.Count > 0;

    private void OnBoardClosed(string boardId)
    {
        lock (gate)
        {
            if (AnyOpen()) return;
            set = null;
            answer = null;
        }
    }
}
