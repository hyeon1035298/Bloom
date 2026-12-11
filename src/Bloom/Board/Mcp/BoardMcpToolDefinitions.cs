namespace Bloom.Board.Mcp;

/// The tools/list entries: the six board tools and the two lab tools. Nothing here runs a program or reads a file.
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
    ];

    private static object Tool(string name, string description, object properties, params string[] required) =>
        new { name, description, inputSchema = new { type = "object", properties, required } };

    private static object Array(object properties, params string[] required) =>
        new { type = "array", items = new { type = "object", properties, required } };
}
