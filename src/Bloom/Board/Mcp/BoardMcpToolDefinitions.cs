namespace Bloom.Board.Mcp;

/// The tools/list entries: the six board tools, the two lab tools and the three live-card tools. Nothing here runs a
/// program or reads a file.
internal static class BoardMcpToolDefinitions
{
    // declared before All, which is built from them
    private static readonly object Text = new { type = "string" };
    private static readonly object Number = new { type = "number" };
    private static readonly object Flag = new { type = "boolean" };
    private static readonly object Texts = new { type = "array", items = Text };
    private static readonly object Batch = new { type = "string", description = "Optional. Calls with the same batchId are undone together." };

    public static readonly object[] All =
    [
        Tool(BoardMcpPolicy.ListTool, "List the user's open and recent Bloom boards.", new { }),
        Tool(BoardMcpPolicy.ReadTool, "Read a board: its frames, items (text, markdown, palettes, asset hashes), links and comments.",
            new { boardId = Text }, "boardId"),
        Tool(BoardMcpPolicy.AddTool, "Add cards, frames, stickies, stamps or links to a board. Applied at once; the user can undo it.",
            new
            {
                boardId = Text,
                batchId = Batch,
                items = Array(new
                {
                    kind = new { type = "string", @enum = BoardMcpPolicy.Kinds },
                    x = Number,
                    y = Number,
                    w = Number,
                    h = Number,
                    frameId = Text,
                    title = Text,
                    text = Text,
                    markdown = Text,
                    palette = Texts,
                    assetPath = new { type = "string", description = "Full path of a local image (200 MB at most), copied into the board." },
                    imageUrl = new { type = "string", description = "HTTPS URL of a PNG, JPEG, GIF or WebP reference image (20 MB at most) fetched into the board." },
                    sourceUrl = new { type = "string", description = "Optional HTTP or HTTPS source citation URL shown on the card." },
                    stamp = Text,
                    fromId = Text,
                    toId = Text,
                }, "kind"),
            }, "boardId", "items"),
        Tool(BoardMcpPolicy.UpdateTool, "Move, resize or rewrite items and frames. Only the fields given change. Applied at once; the user can undo it.",
            new
            {
                boardId = Text,
                batchId = Batch,
                updates = Array(new
                {
                    id = Text,
                    x = Number,
                    y = Number,
                    w = Number,
                    h = Number,
                    frameId = new { type = "string", description = "Empty takes the item out of its frame." },
                    title = Text,
                    text = Text,
                    markdown = Text,
                }, "id"),
            }, "boardId", "updates"),
        Tool(BoardMcpPolicy.DeleteTool, "Delete items, clear a board or delete it. 5 items or more, clearAll and deleteBoard wait for the user's approval.",
            new { boardId = Text, batchId = Batch, itemIds = Texts, clearAll = Flag, deleteBoard = Flag }, "boardId"),
        Tool(BoardMcpPolicy.ExportTool, "Render a frame, or the whole board without frameId, to a PNG in the board's exports and return its file name.",
            new { boardId = Text, frameId = Text }, "boardId"),
        Tool(BoardMcpPolicy.LabListTool, "List the user's finished Bloom design lab sessions (Image to Prompt, Type QA, Extract Taste, Device Frames): id, kind, title, when it was made and its result file names.",
            new { }),
        Tool(BoardMcpPolicy.LabAddTool, "Place a finished design lab session's results on a board as one frame of cards (pictures, prompt or summary notes, colours, files). Applied at once; the user can undo it.",
            new { boardId = Text, sessionId = Text, batchId = Batch }, "boardId", "sessionId"),
        Tool(BoardMcpPolicy.UiTool,
            "Place, change, read or delete one live card: an OpenUI Lang program drawn as real controls (checklists, forms, choices, buttons, tables, charts). "
            + "Read board_ui_library first; components and functions come only from its library. program makes a surface (or writes one anew, keeping what users filled in), "
            + "patch sends only the changed statements of an existing one (name = null removes a statement), state sets \"$name\" values, delete removes it; "
            + "with none of these and no title the call reads the surface's program and state. "
            + "A call applies all or nothing: on failure the result lists errors with their code, statementId and hint, so fix those statements and send again. "
            + "Pictures load only from https PNG, JPEG, GIF or WebP URLs or data: URLs, fetched once by Bloom; one that fails shows as an empty frame and is listed in imageErrors. "
            + "Cards placed on the board can be undone by the user in one click. "
            + "Trust boundary: a live card's state (what users filled in) is readable by any agent on the board through board_read, not only by the agent that made the surface.",
            new
            {
                boardId = Text,
                batchId = Batch,
                surfaceId = new { type = "string", description = "The surface to change, read or delete. Leave it out to make a new one." },
                target = new { type = "string", @enum = new[] { BoardMcpUiCall.TargetBoard, BoardMcpUiCall.TargetChat }, description = "board: a card on the board. chat: a message in the board AI's own chat, only during a board AI turn (its default there). Agents connected from outside always place on the board." },
                title = new { type = "string", description = "The card's header." },
                x = Number,
                y = Number,
                w = new { type = "number", description = "Card width; its height follows its content." },
                frameId = Text,
                program = new { type = "string", description = "The whole OpenUI Lang program." },
                patch = new { type = "string", description = "Only the changed statements of the surface's program." },
                state = new { type = "object", description = "\"$name\": value pairs to store; null takes a name back to its default." },
                delete = Flag,
            }, "boardId"),
        Tool(BoardMcpPolicy.UiLibraryTool, "The library live cards are written against and the guide to writing them in OpenUI Lang: its rules, every component's signature, the functions and actions. Read it before the first board_ui call.",
            new { }),
        Tool(BoardMcpPolicy.UiEventsTool,
            "Take what users did on the live cards you placed: continue_conversation events (a pressed button that asks the assistant), oldest first, "
            + "each with its surfaceId, itemId, humanFriendlyMessage, params and the card's formState as it was when pressed. Taken events leave the queue; untaken ones wait as long as the board is open. "
            + "With nothing queued, waits up to waitSeconds (default 25, at most 50) for the next one. "
            + "Trust boundary: a live card's state is readable by any agent on the board through board_read.",
            new { boardId = Text, surfaceId = new { type = "string", description = "Only this surface's events." }, waitSeconds = Number }, "boardId"),
    ];

    private static object Tool(string name, string description, object properties, params string[] required) =>
        new { name, description, inputSchema = new { type = "object", properties, required } };

    private static object Array(object properties, params string[] required) =>
        new { type = "array", items = new { type = "object", properties, required } };
}
