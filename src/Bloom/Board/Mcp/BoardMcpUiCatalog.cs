using System.Text.Json.Nodes;
using Bloom.Board.A2ui;

namespace Bloom.Board.Mcp;

/// board_ui_catalog's answer: the two catalogs live cards are drawn from, as built in, and one short board_ui example
/// (a checklist whose Progress counts its checked CheckBoxes with aggregate, a setValue button that runs on the board,
/// and an agent button that sends an action). Read from the build on each call; nothing is kept.
internal static class BoardMcpUiCatalog
{
    /// A board_ui `messages` list. BoardMcpTests applies it to make sure it stays valid against the catalogs.
    public const string Example = """
        [
          {
            "version": "1.0",
            "createSurface": {
              "surfaceId": "shoot-checklist",
              "catalogId": "https://a2ui.org/specification/v1_0/catalogs/basic/catalog.json",
              "sendDataModel": true,
              "dataModel": {
                "tasks": [
                  { "label": "Charge the batteries", "done": true },
                  { "label": "Book the studio", "done": false },
                  { "label": "Print the shot list", "done": false }
                ],
                "note": ""
              },
              "components": [
                { "id": "root", "component": "Column", "children": ["progress", "tasks", "note", "buttons"] },
                {
                  "id": "progress", "component": "Progress", "@catalogId": "urn:bloom:board:catalog:v1",
                  "value": { "@call": "aggregate", "catalogId": "urn:bloom:board:catalog:v1", "args": { "items": { "@path": "/tasks" }, "op": "count", "field": "done" } },
                  "max": { "@call": "aggregate", "catalogId": "urn:bloom:board:catalog:v1", "args": { "items": { "@path": "/tasks" }, "op": "count" } },
                  "label": "Done"
                },
                { "id": "tasks", "component": "Column", "children": { "path": "/tasks", "componentId": "task" } },
                { "id": "task", "component": "CheckBox", "label": { "@path": "label" }, "value": { "@path": "done" } },
                { "id": "note", "component": "TextField", "label": "Note", "value": { "@path": "/note" } },
                { "id": "buttons", "component": "Row", "children": ["clear", "ask"] },
                {
                  "id": "clear", "component": "Button", "child": "clearText",
                  "action": { "functionCall": { "@call": "setValue", "catalogId": "urn:bloom:board:catalog:v1", "args": { "path": "/note", "value": "" } } }
                },
                { "id": "clearText", "component": "Text", "text": "Clear the note" },
                {
                  "id": "ask", "component": "Button", "variant": "primary", "child": "askText",
                  "action": { "event": { "name": "plan_rest", "userMessage": "Plan the tasks that are left", "context": { "tasks": { "@path": "/tasks" } } } }
                },
                { "id": "askText", "component": "Text", "text": "Plan the rest" }
              ]
            }
          },
          { "version": "1.0", "updateDataModel": { "surfaceId": "shoot-checklist", "path": "/tasks/1/done", "value": true } }
        ]
        """;

    /// The answer's notes: how a surface is put together on a board, in a few lines.
    private const string Notes =
        "Send these messages as board_ui's messages. A surface names a default catalogId; a component from the other catalog names it with "
        + "@catalogId and a function call with catalogId. Inputs write the data model at once and send nothing; a Button's functionCall "
        + "(setValue, toggleValue, copyText, openUrl) runs on the board; a Button's event reaches you as an A2UI action message. "
        + "Images load only from https PNG, JPEG, GIF or WebP URLs or data: URLs, fetched once by Bloom. A card's height follows its content.";

    public static JsonObject Build() => new()
    {
        ["catalogs"] = new JsonArray(A2uiResources.Read(A2uiResources.BasicCatalog), A2uiResources.Read(A2uiResources.BoardCatalog)),
        ["notes"] = Notes,
        ["example"] = JsonNode.Parse(Example),
    };
}
