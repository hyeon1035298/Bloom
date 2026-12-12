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
using Bloom.Board.App;
using Bloom.Board.Mcp;
using Bloom.Board.OpenUi;
using Bloom.Ui;
using Bloom.Ui.Board;

namespace Bloom.App;

/// `--qa-set board-mcp`: an external agent's live-card round trip through the real relay. A scratch board opens off the
/// screen, and this Bloom starts `<its own exe> --board-mcp <the board MCP's pipe>` as a child with redirected stdio and
/// no window, then speaks JSON-RPC lines through it as an agent does: initialize, tools/list, board_ui_library, a
/// checklist program placed with board_ui, board_read, a bad program refused with its errors and the board unchanged
/// (all but the card's measured height), a state write, the card's agent button pressed here (OpenUiSession.Trigger on
/// that button, its event handed to BoardUiEvents on the UI thread as the card does), board_ui_events twice, target chat
/// refused, and the batch undone as the notice's button does it. One line per step in board-mcp.txt (what was asked,
/// what came back, PASS or FAIL) and the board with the card in board-mcp-1-board.png.
internal static partial class Captures
{
    /// How long one reply from the relay may take before the run stops.
    private static readonly TimeSpan RelayReplyWait = TimeSpan.FromSeconds(15);

    /// How long the relay may take to end once its input is closed.
    private const int RelayExitMs = 5000;

    /// How long the board may take to close after its window did.
    private const int BoardCloseMs = 5000;

    private const string McpQaSurface = "qa-checklist";

    /// The agent button's statement and the message its event carries in McpQaChecklist.
    private const string McpQaButton = "ask";
    private const string McpQaMessage = "Plan the tasks that are left";

    /// The checklist's state variable, as the stored state names it.
    private const string McpQaDone = "$done";

    /// What board_ui places: Progress counting the checked items, a check box group bound to $done, and an agent button.
    private const string McpQaChecklist = """
        root = Stack([bar, list, ask])
        $done = {batteries: true}
        bar = Progress(@CountChecked($done), 3, "Done")
        list = CheckBoxGroup("done", [c1, c2, c3], null, $done)
        c1 = CheckBoxItem("Charge the batteries", "", "batteries")
        c2 = CheckBoxItem("Book the studio", "", "studio")
        c3 = CheckBoxItem("Print the shot list", "", "shots")
        ask = Button("Plan the rest", @ToAssistant("Plan the tasks that are left"), "primary")
        """;

    /// A program the library refuses: a component it does not have.
    private const string McpQaBadProgram = "root = Stack([x])\nx = NoSuchPart(\"label\")";

    private const string McpQaChatProgram = "root = TextContent(\"Hello\")";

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

            // which of the three items are ticked in the card's state as board_read shows it ("" when it has none)
            static string Done(JsonElement card) =>
                card.TryGetProperty("state", out var s) && s.ValueKind == JsonValueKind.Object && s.TryGetProperty(McpQaDone, out var done) && done.ValueKind == JsonValueKind.Object
                    ? string.Concat(new[] { "batteries", "studio", "shots" }.Select(k => done.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.True ? "1" : "0"))
                    : "";

            static string Text(JsonElement body, string name) =>
                body.ValueKind == JsonValueKind.Object && body.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

            // initialize, as an agent opens the session
            var init = await Rpc("initialize", new { protocolVersion = "2025-06-18", capabilities = new { }, clientInfo = new { name = "qa", version = "1.0" } });
            var info = init.GetProperty("result");
            string server = info.GetProperty("serverInfo").GetProperty("name").GetString() ?? "";
            Step(server == BoardMcpHandler.Server, "initialize", "protocolVersion 2025-06-18",
                $"server {server} {info.GetProperty("serverInfo").GetProperty("version").GetString()}, protocol {info.GetProperty("protocolVersion").GetString()}");
            await proc.StandardInput.WriteLineAsync(JsonSerializer.Serialize(new { jsonrpc = "2.0", method = "notifications/initialized" }));

            // tools/list: the three live-card tools are there
            var tools = (await Rpc("tools/list", null)).GetProperty("result").GetProperty("tools").EnumerateArray().Select(t => t.GetProperty("name").GetString()).ToList();
            string[] uiTools = [BoardMcpPolicy.UiTool, BoardMcpPolicy.UiLibraryTool, BoardMcpPolicy.UiEventsTool];
            Step(uiTools.All(tools.Contains), "tools/list", "-", $"{tools.Count} tools, live-card tools [{string.Join(", ", uiTools.Where(tools.Contains))}]");

            // board_ui_library
            var library = await Tool(BoardMcpPolicy.UiLibraryTool, new { });
            string libraryId = Text(library.Body, "library");
            int guide = Text(library.Body, "guide").Length;
            Step(!library.IsError && libraryId == BloomBoardLibrary.Id && guide > 0, "board_ui_library", "-", $"library {libraryId}, guide {guide} chars");

            // board_ui: the checklist onto the board
            var made = await Tool(BoardMcpPolicy.UiTool, new { boardId, surfaceId = McpQaSurface, title = "QA checklist", x = -200, y = -160, w = 320, program = McpQaChecklist });
            string batchId = Text(made.Body, "batchId"), itemId = Text(made.Body, "itemId");
            Step(!made.IsError && Text(made.Body, "where") == "board" && Text(made.Body, "change") == "created" && itemId.Length > 0,
                "board_ui create", $"program {McpQaSurface} (Progress over 3 check boxes, agent button {McpQaButton})",
                made.IsError ? made.Text : $"surface {Text(made.Body, "surfaceId")} {Text(made.Body, "where")} {Text(made.Body, "change")}, item {itemId}, batch {batchId}");

            // board_read: the card with its program and state
            var board = await Read();
            var card = Card(board);
            Step(card is { } c1 && c1.GetProperty("id").GetString() == itemId && Done(c1) == "100", "board_read", "boardId",
                card is { } c2 ? $"item {Text(c2, "id")} kind {Text(c2, "kind")} title \"{Text(c2, "title")}\" surfaceId {Text(c2, "surfaceId")} done [{Done(c2)}]" : "no card with surfaceId " + McpQaSurface);

            // a bad program: refused with its errors, and the board as it was
            string itemsBefore = Shape(board);
            var bad = await Tool(BoardMcpPolicy.UiTool, new { boardId, surfaceId = McpQaSurface, program = McpQaBadProgram });
            var error = bad.Body.ValueKind == JsonValueKind.Object && bad.Body.TryGetProperty("errors", out var errors) && errors.GetArrayLength() > 0 ? errors[0] : default;
            string code = Text(error, "code");
            bool unchanged = Shape(await Read()) == itemsBefore;
            Step(code.Length > 0 && unchanged, "board_ui bad program", "a component the library does not have",
                $"isError {bad.IsError}, code {code}, message \"{(code.Length > 0 ? Text(error, "message") : bad.Text)}\", board unchanged {unchanged}");

            // a state write, then board_read shows the new value
            var update = await Tool(BoardMcpPolicy.UiTool, new { boardId, surfaceId = McpQaSurface, state = new Dictionary<string, object> { [McpQaDone] = new { batteries = true, studio = true } } });
            string change = update.IsError ? update.Text : Text(update.Body, "change");
            Step(!update.IsError && change == "updated", "board_ui state", "$done.studio = true", $"change {change}, batch {(update.IsError ? "-" : Text(update.Body, "batchId"))}");
            var updated = Card(await Read());
            Step(updated is { } u1 && Done(u1) == "110", "board_read after update", "boardId", updated is { } u2 ? $"done [{Done(u2)}]" : "no card");

            // the agent button pressed: its event from the session, handed to BoardUiEvents as the card does
            var item = manager.Snapshot(boardId).Items.Find(i => i.Id == itemId);
            var session = item?.Ui is { } ui ? BoardUiPrograms.Open(ui) : null;
            var fired = session is not null && FindNode(session.Root, McpQaButton) is { } button ? session.Trigger(button).Events : [];
            var pressed = fired.Count > 0 ? fired[0] : null;
            if (pressed is { Type: OpenUiEvent.ContinueConversation })
            {
                manager.UiEvents.Send(boardId, itemId, pressed);
                var waiting = manager.UiEvents.StateOf(boardId, itemId);
                Step(waiting == BoardUiActionState.Waiting, "agent button", $"UiEvents.Send({McpQaButton}) on the UI thread {Application.Current.Dispatcher.CheckAccess()}",
                    $"event {pressed.Type} \"{pressed.HumanFriendlyMessage}\", card state {waiting}");
            }
            else
            {
                Step(false, "agent button", McpQaButton, $"event {pressed?.Type ?? "none"}");
            }

            // board_ui_events: the event, then nothing
            var clock = Stopwatch.StartNew();
            var events = await Tool(BoardMcpPolicy.UiEventsTool, new { boardId, waitSeconds = 5 });
            long firstMs = clock.ElapsedMilliseconds;
            List<JsonElement> taken = !events.IsError && events.Body.ValueKind == JsonValueKind.Object && events.Body.TryGetProperty("events", out var list) ? list.EnumerateArray().ToList() : [];
            var first = taken.Count > 0 ? taken[0] : default;
            bool withState = first.ValueKind == JsonValueKind.Object && first.TryGetProperty("formState", out var formState) && formState.ValueKind == JsonValueKind.Object;
            Step(taken.Count == 1 && Text(first, "type") == OpenUiEvent.ContinueConversation && Text(first, "humanFriendlyMessage") == McpQaMessage && Text(first, "surfaceId") == McpQaSurface && withState,
                "board_ui_events", "waitSeconds 5",
                $"{taken.Count} event(s) in {firstMs} ms: {(first.ValueKind == JsonValueKind.Object ? $"{Text(first, "type")} \"{Text(first, "humanFriendlyMessage")}\" on {Text(first, "surfaceId")}" : events.Text)}, form state sent {withState}, card state now {manager.UiEvents.StateOf(boardId, itemId)}");
            clock.Restart();
            var again = await Tool(BoardMcpPolicy.UiEventsTool, new { boardId, waitSeconds = 1 });
            int left = !again.IsError && again.Body.ValueKind == JsonValueKind.Object && again.Body.TryGetProperty("events", out var rest) ? rest.GetArrayLength() : -1;
            Step(left == 0, "board_ui_events again", "waitSeconds 1", $"{left} event(s) after {clock.ElapsedMilliseconds} ms");

            // target chat from an agent outside: refused
            var chat = await Tool(BoardMcpPolicy.UiTool, new { boardId, target = "chat", program = McpQaChatProgram });
            Step(chat.IsError, "board_ui target chat", "program, target chat", $"isError {chat.IsError}, \"{chat.Text}\"");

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

            // the board closes with its window
            window.Close();
            for (int i = 0; i < BoardCloseMs / 100 && manager.IsOpen(boardId); i++) await Task.Delay(100);
            Step(!manager.IsOpen(boardId), "board closed", "board window closed", $"board open {manager.IsOpen(boardId)}");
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

    /// The node of statement `id` under `node`; null when there is none.
    private static OpenUiNode? FindNode(OpenUiNode? node, string id)
    {
        if (node is null) return null;
        if (node.StatementId == id) return node;
        foreach (var child in node.Children())
        {
            if (FindNode(child, id) is { } found) return found;
        }
        return null;
    }
}
