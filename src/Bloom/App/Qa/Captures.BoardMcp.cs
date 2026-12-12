using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using System.Windows;
using Bloom.Ai;
using Bloom.Board.A2ui;
using Bloom.Board.App;
using Bloom.Board.Mcp;
using Bloom.Ui;
using Bloom.Ui.Board;

namespace Bloom.App;

/// `--qa-set board-mcp`: an external agent's live-card round trip through the real relay. A scratch board opens off the
/// screen, and this Bloom starts `<its own exe> --board-mcp <the board MCP's pipe>` as a child with redirected stdio and
/// no window, then speaks JSON-RPC lines through it as an agent does: initialize, tools/list, board_ui_catalog, a
/// checklist placed with board_ui, board_read, a bad message refused with VALIDATION_FAILED and the board unchanged (all
/// but the card's measured height),
/// updateDataModel, the card's agent button pressed here (the action the A2UI core resolves for that button, handed to
/// BoardUiEvents on the UI thread as the card does), board_ui_events twice, target chat refused, and the batch undone as
/// the notice's button does it. One line per step in board-mcp.txt (what was asked, what came back, PASS or FAIL), the
/// board with the card in board-mcp-1-board.png, and whether the parsed catalogs went with the last board.
internal static partial class Captures
{
    /// How long one reply from the relay may take before the run stops.
    private static readonly TimeSpan RelayReplyWait = TimeSpan.FromSeconds(15);

    /// How long the relay may take to end once its input is closed.
    private const int RelayExitMs = 5000;

    /// How long the board may take to close after its window did.
    private const int BoardCloseMs = 5000;

    private const string McpQaSurface = "qa-checklist";

    /// The agent button's component id and event name in McpQaChecklist.
    private const string McpQaButton = "ask";
    private const string McpQaEvent = "plan_rest";

    /// What board_ui places: Progress counting the checked CheckBoxes with aggregate, and an agent button.
    private const string McpQaChecklist = """
        [
          {
            "version": "1.0",
            "createSurface": {
              "surfaceId": "qa-checklist",
              "catalogId": "https://a2ui.org/specification/v1_0/catalogs/basic/catalog.json",
              "sendDataModel": true,
              "dataModel": {
                "tasks": [
                  { "label": "Charge the batteries", "done": true },
                  { "label": "Book the studio", "done": false },
                  { "label": "Print the shot list", "done": false }
                ]
              },
              "components": [
                { "id": "root", "component": "Column", "children": ["progress", "tasks", "ask"] },
                {
                  "id": "progress", "component": "Progress", "@catalogId": "urn:bloom:board:catalog:v1",
                  "value": { "@call": "aggregate", "catalogId": "urn:bloom:board:catalog:v1", "args": { "items": { "@path": "/tasks" }, "op": "count", "field": "done" } },
                  "max": { "@call": "aggregate", "catalogId": "urn:bloom:board:catalog:v1", "args": { "items": { "@path": "/tasks" }, "op": "count" } },
                  "label": "Done"
                },
                { "id": "tasks", "component": "Column", "children": { "path": "/tasks", "componentId": "task" } },
                { "id": "task", "component": "CheckBox", "label": { "@path": "label" }, "value": { "@path": "done" } },
                {
                  "id": "ask", "component": "Button", "variant": "primary", "child": "askText",
                  "action": { "event": { "name": "plan_rest", "userMessage": "Plan the tasks that are left", "context": { "tasks": { "@path": "/tasks" } } } }
                },
                { "id": "askText", "component": "Text", "text": "Plan the rest" }
              ]
            }
          }
        ]
        """;

    /// A message the basic catalog refuses: a CheckBox label that is a number.
    private const string McpQaBadMessage = """
        [{ "version": "1.0", "updateComponents": { "surfaceId": "qa-checklist", "components": [{ "id": "task", "component": "CheckBox", "label": 42, "value": { "@path": "done" } }] } }]
        """;

    private const string McpQaUpdate = """
        [{ "version": "1.0", "updateDataModel": { "surfaceId": "qa-checklist", "path": "/tasks/1/done", "value": true } }]
        """;

    private const string McpQaChatSurface = """
        [{ "version": "1.0", "createSurface": { "surfaceId": "qa-chat", "catalogId": "https://a2ui.org/specification/v1_0/catalogs/basic/catalog.json",
           "components": [{ "id": "root", "component": "Text", "text": "Hello" }] } }]
        """;

    private static async Task BoardMcpRun(Host host, Launcher w, string dir)
    {
        var log = new StringBuilder();
        int passed = 0, failed = 0;
        void Step(bool ok, string name, string asked, string answer)
        {
            log.AppendLine($"{(ok ? "PASS" : "FAIL")} {name} | {asked} | {answer}");
            if (ok) passed++;
            else failed++;
        }

        bool offscreen = BoardWindow.OffScreenForQa;
        BoardWindow.OffScreenForQa = true;
        var manager = host.Boards;
        bool mcpWasRunning = manager.McpRunning;
        Process? relay = null;
        try
        {
            string boardId = manager.Create("Board MCP QA").Id;
            if (host.OpenBoard(boardId) is not { } window)
            {
                log.AppendLine("FAIL board | open | not opened");
                return;
            }
            for (int i = 0; i < 40 && !window.IsLoaded; i++) await Task.Delay(100);
            manager.StartMcp();

            var start = new ProcessStartInfo(Environment.ProcessPath ?? throw new InvalidOperationException("No exe path."))
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardInputEncoding = new UTF8Encoding(false),
                StandardOutputEncoding = Encoding.UTF8,
            };
            start.ArgumentList.Add(BoardAiCoordinator.BoardMcpFlag);
            start.ArgumentList.Add(manager.McpPipeName);
            var proc = ChildProcess.Spawn(start) ?? throw new InvalidOperationException("The relay did not start.");
            relay = proc;
            proc.StandardInput.NewLine = "\n";
            var stderr = proc.StandardError.ReadToEndAsync();
            log.AppendLine($"relay: started ({Path.GetFileName(start.FileName)} {BoardAiCoordinator.BoardMcpFlag} <pipe>, no window), running {!proc.HasExited}");

            int nextId = 0;
            async Task<JsonElement> Rpc(string method, object? pars)
            {
                string line = JsonSerializer.Serialize(new { jsonrpc = "2.0", id = ++nextId, method, @params = pars });
                await proc.StandardInput.WriteLineAsync(line);
                await proc.StandardInput.FlushAsync();
                var read = proc.StandardOutput.ReadLineAsync();
                if (await Task.WhenAny(read, Task.Delay(RelayReplyWait)) != read) throw new TimeoutException($"No reply to {method} in {RelayReplyWait.TotalSeconds:0} s.");
                string reply = await read ?? throw new EndOfStreamException($"The relay ended before answering {method}.");
                using var doc = JsonDocument.Parse(reply);
                return doc.RootElement.Clone();
            }

            // a tools/call: the tool's text (parsed when it is JSON) and its isError
            async Task<(JsonElement Body, string Text, bool IsError)> Tool(string name, object args)
            {
                var result = (await Rpc("tools/call", new { name, arguments = args })).GetProperty("result");
                string text = result.GetProperty("content")[0].GetProperty("text").GetString() ?? "";
                bool isError = result.GetProperty("isError").GetBoolean();
                JsonElement body = default;
                if (text.StartsWith('{'))
                {
                    using var doc = JsonDocument.Parse(text);
                    body = doc.RootElement.Clone();
                }
                return (body, text, isError);
            }

            async Task<JsonElement> Read() => (await Tool(BoardMcpPolicy.ReadTool, new { boardId })).Body;

            static JsonElement? Card(JsonElement board) =>
                board.GetProperty("items").EnumerateArray().Where(i => i.TryGetProperty("surfaceId", out var s) && s.GetString() == McpQaSurface).Select(i => (JsonElement?)i).FirstOrDefault();

            // the board's items as board_read shows them, less a live card's height: the open window measures the card's
            // content and writes its height on its own, off the undo stack, whenever it lays the card out
            static string Shape(JsonElement board) => string.Join("\n", board.GetProperty("items").EnumerateArray().Select(i =>
            {
                var item = JsonNode.Parse(i.GetRawText())!.AsObject();
                item.Remove("h");
                return item.ToJsonString();
            }));

            static string Done(JsonElement card) =>
                string.Join("", card.GetProperty("data").GetProperty("tasks").EnumerateArray().Select(t => t.GetProperty("done").GetBoolean() ? "1" : "0"));

            // initialize, as an agent opens the session
            var init = await Rpc("initialize", new { protocolVersion = "2025-06-18", capabilities = new { }, clientInfo = new { name = "qa", version = "1.0" } });
            var info = init.GetProperty("result");
            string server = info.GetProperty("serverInfo").GetProperty("name").GetString() ?? "";
            Step(server == BoardMcpHandler.Server, "initialize", "protocolVersion 2025-06-18",
                $"server {server} {info.GetProperty("serverInfo").GetProperty("version").GetString()}, protocol {info.GetProperty("protocolVersion").GetString()}");
            await proc.StandardInput.WriteLineAsync(JsonSerializer.Serialize(new { jsonrpc = "2.0", method = "notifications/initialized" }));

            // tools/list: the three live-card tools are there
            var tools = (await Rpc("tools/list", null)).GetProperty("result").GetProperty("tools").EnumerateArray().Select(t => t.GetProperty("name").GetString()).ToList();
            string[] uiTools = [BoardMcpPolicy.UiTool, BoardMcpPolicy.UiCatalogTool, BoardMcpPolicy.UiEventsTool];
            Step(uiTools.All(tools.Contains), "tools/list", "-", $"{tools.Count} tools, live-card tools [{string.Join(", ", uiTools.Where(tools.Contains))}]");

            // board_ui_catalog
            var catalog = await Tool(BoardMcpPolicy.UiCatalogTool, new { });
            List<string?> catalogIds = catalog.IsError ? [] : catalog.Body.GetProperty("catalogs").EnumerateArray().Select(c => c.GetProperty("catalogId").GetString()).ToList();
            Step(!catalog.IsError && catalogIds.SequenceEqual([A2uiCatalog.BasicId, A2uiCatalog.BoardId]), "board_ui_catalog", "-",
                $"catalogs [{string.Join(", ", catalogIds)}], example messages {(catalog.IsError ? 0 : catalog.Body.GetProperty("example").GetArrayLength())}, kept while the board is open {manager.UiCatalogs.Kept}");

            // board_ui: the checklist onto the board
            var made = await Tool(BoardMcpPolicy.UiTool, new { boardId, title = "QA checklist", x = -200, y = -160, w = 320, messages = JsonNode.Parse(McpQaChecklist) });
            string batchId = "", itemId = "";
            if (!made.IsError && made.Body.GetProperty("surfaces") is { ValueKind: JsonValueKind.Array } placed && placed.GetArrayLength() == 1)
            {
                batchId = made.Body.GetProperty("batchId").GetString() ?? "";
                itemId = placed[0].GetProperty("itemId").GetString() ?? "";
                Step(placed[0].GetProperty("where").GetString() == "board" && placed[0].GetProperty("change").GetString() == "created" && itemId.Length > 0,
                    "board_ui create", $"createSurface {McpQaSurface} (Progress + aggregate over 3 CheckBoxes, agent button {McpQaButton})",
                    $"surface {placed[0].GetProperty("surfaceId").GetString()} {placed[0].GetProperty("where").GetString()} {placed[0].GetProperty("change").GetString()}, item {itemId}, batch {batchId}");
            }
            else
            {
                Step(false, "board_ui create", "createSurface " + McpQaSurface, made.Text);
            }

            // board_read: the card with its surface and data
            var board = await Read();
            var card = Card(board);
            Step(card is { } c1 && c1.GetProperty("id").GetString() == itemId && Done(c1) == "100", "board_read", "boardId",
                card is { } c2 ? $"item {c2.GetProperty("id").GetString()} kind {c2.GetProperty("kind").GetString()} title \"{c2.GetProperty("title").GetString()}\" surfaceId {c2.GetProperty("surfaceId").GetString()} data {c2.GetProperty("data").GetRawText()}" : "no card with surfaceId " + McpQaSurface);

            // a bad message: refused with its path, and the board as it was
            string itemsBefore = Shape(board);
            var bad = await Tool(BoardMcpPolicy.UiTool, new { boardId, messages = JsonNode.Parse(McpQaBadMessage) });
            var error = bad.Body.ValueKind == JsonValueKind.Object && bad.Body.TryGetProperty("errors", out var errors) && errors.GetArrayLength() > 0 ? errors[0].GetProperty("error") : default;
            string code = error.ValueKind == JsonValueKind.Object ? error.GetProperty("code").GetString() ?? "" : "";
            string path = error.ValueKind == JsonValueKind.Object && error.TryGetProperty("path", out var p) ? p.GetString() ?? "" : "";
            bool unchanged = Shape(await Read()) == itemsBefore;
            Step(bad.IsError && code == "VALIDATION_FAILED" && path.Length > 0 && unchanged, "board_ui bad message", "updateComponents with a CheckBox label 42",
                $"isError {bad.IsError}, code {code}, path {path}, message \"{(error.ValueKind == JsonValueKind.Object ? error.GetProperty("message").GetString() : bad.Text)}\", board unchanged {unchanged}");

            // updateDataModel, then board_read shows the new value
            var update = await Tool(BoardMcpPolicy.UiTool, new { boardId, messages = JsonNode.Parse(McpQaUpdate) });
            string change = update.IsError ? update.Text : update.Body.GetProperty("surfaces")[0].GetProperty("change").GetString() ?? "";
            Step(!update.IsError && change == "updated", "board_ui updateDataModel", "/tasks/1/done = true", $"change {change}, batch {(update.IsError ? "-" : update.Body.GetProperty("batchId").GetString())}");
            var updated = Card(await Read());
            Step(updated is { } u1 && Done(u1) == "110", "board_read after update", "boardId", updated is { } u2 ? $"done [{Done(u2)}]" : "no card");

            // the agent button pressed: the action the core resolves for it, handed to BoardUiEvents as the card does
            var item = manager.Snapshot(boardId).Items.Find(i => i.Id == itemId);
            var catalogs = manager.UiCatalogs.Set();
            var action = item?.Ui is { } ui ? BoardUiSurfaces.StateOf(ui, catalogs).Resolve(catalogs).Find(McpQaButton)?.Action : null;
            if (action is { Kind: A2uiActionKind.SendToAgent })
            {
                var message = action.ToMessage(DateTimeOffset.UtcNow);
                manager.UiEvents.Send(boardId, itemId, message);
                var waiting = manager.UiEvents.StateOf(boardId, itemId);
                Step(waiting == BoardUiActionState.Waiting, "agent button", $"UiEvents.Send({McpQaButton}) on the UI thread {Application.Current.Dispatcher.CheckAccess()}",
                    $"event {A2uiJson.AsString(message["action"]?["name"])}, card state {waiting}");
            }
            else
            {
                Step(false, "agent button", McpQaButton, $"resolved {action?.Kind.ToString() ?? "nothing"}");
            }

            // board_ui_events: the action, then nothing
            var clock = Stopwatch.StartNew();
            var events = await Tool(BoardMcpPolicy.UiEventsTool, new { boardId, waitSeconds = 5 });
            long firstMs = clock.ElapsedMilliseconds;
            List<JsonElement> taken = events.IsError ? [] : events.Body.GetProperty("messages").EnumerateArray().ToList();
            var first = taken.Count > 0 && taken[0].TryGetProperty("action", out var a) ? a : default;
            bool withData = !events.IsError && events.Body.TryGetProperty("dataModel", out var model) && model.GetProperty("surfaces").TryGetProperty(McpQaSurface, out _);
            Step(taken.Count == 1 && first.ValueKind == JsonValueKind.Object && first.GetProperty("name").GetString() == McpQaEvent && first.GetProperty("surfaceId").GetString() == McpQaSurface && withData,
                "board_ui_events", "waitSeconds 5",
                $"{taken.Count} message(s) in {firstMs} ms: {(first.ValueKind == JsonValueKind.Object ? $"action {first.GetProperty("name").GetString()} from {first.GetProperty("sourceComponentId").GetString()} on {first.GetProperty("surfaceId").GetString()}, context {first.GetProperty("context").GetRawText()}" : events.Text)}, data model sent {withData}, card state now {manager.UiEvents.StateOf(boardId, itemId)}");
            clock.Restart();
            var again = await Tool(BoardMcpPolicy.UiEventsTool, new { boardId, waitSeconds = 1 });
            int left = again.IsError ? -1 : again.Body.GetProperty("messages").GetArrayLength();
            Step(left == 0, "board_ui_events again", "waitSeconds 1", $"{left} message(s) after {clock.ElapsedMilliseconds} ms");

            // target chat from an agent outside: refused
            var chat = await Tool(BoardMcpPolicy.UiTool, new { boardId, target = "chat", messages = JsonNode.Parse(McpQaChatSurface) });
            Step(chat.IsError, "board_ui target chat", "createSurface qa-chat, target chat", $"isError {chat.IsError}, \"{chat.Text}\"");

            // the board with the card, before it is undone
            var state = window.StateForQa;
            state.RefreshSnapshot();
            if (state.FindLiveItem(itemId) is { } shown)
            {
                await ViewAt(state, window.SurfaceForQa, new Point(shown.X + (shown.W / 2), shown.Y + (shown.H / 2)), 1.0);
                await Task.Delay(400);
            }
            Shots.Save((FrameworkElement)window.Content, Path.Combine(dir, "board-mcp-1-board.png"));

            // the notice's undo of the batch that placed the card
            var undone = manager.UndoAiBatch(boardId, batchId);
            var gone = Card(await Read());
            Step(undone.Count > 0 && gone is null && !manager.CanUndoAiBatch(boardId, batchId), "undo AI batch", $"UndoAiBatch({batchId})",
                $"{undone.Count} op(s) applied, card on the board {gone is not null}, undo still offered {manager.CanUndoAiBatch(boardId, batchId)}");

            // the relay ends when its input closes
            proc.StandardInput.Close();
            bool exited = proc.WaitForExit(RelayExitMs);
            string err = exited ? (await stderr).Trim() : "";
            Step(exited && proc.ExitCode == 0, "relay end", "stdin closed", exited ? $"exit {proc.ExitCode}{(err.Length > 0 ? ", stderr " + err : "")}" : "still running");

            // the last board closes: the parsed catalogs go with it
            window.Close();
            for (int i = 0; i < BoardCloseMs / 100 && manager.IsOpen(boardId); i++) await Task.Delay(100);
            Step(!manager.IsOpen(boardId) && !manager.UiCatalogs.Kept, "catalogs after the last board", "board window closed",
                $"board open {manager.IsOpen(boardId)}, catalogs kept {manager.UiCatalogs.Kept}");
        }
        catch (Exception e)
        {
            log.AppendLine("FAIL error | " + e);
            failed++;
        }
        finally
        {
            if (relay is { HasExited: false })
            {
                try
                {
                    relay.Kill();
                }
                catch (InvalidOperationException)
                {
                    // it ended meanwhile
                }
            }
            relay?.Dispose();
            if (!mcpWasRunning) manager.StopMcp();
            BoardWindow.CloseAll();
            BoardWindow.OffScreenForQa = offscreen;
            log.AppendLine($"result: {passed} passed, {failed} failed");
            await File.WriteAllTextAsync(Path.Combine(dir, "board-mcp.txt"), log.ToString());
        }
    }
}
