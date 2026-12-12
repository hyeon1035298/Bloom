using System;
using System.Collections.Generic;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Core;

namespace Bloom.Board.Mcp;

/// The board MCP server's messages: JSON-RPC 2.0, one line each, tools only. What a tool may do is BoardMcpPolicy's.
internal sealed class BoardMcpHandler
{
    public const string Server = "bloom-board";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, // card text in Korean or Japanese stays short for the model
    };

    private readonly BoardMcpPolicy policy;

    public BoardMcpHandler(BoardMcpPolicy policy) => this.policy = policy;

    /// One message → the reply line; null for notifications, replies and what is not JSON-RPC.
    public async Task<string?> Answer(string line, CancellationToken ct = default)
    {
        JsonElement id;
        string method;
        JsonElement pars = default;
        try
        {
            using var doc = JsonDocument.Parse(line);
            var r = doc.RootElement;
            if (r.ValueKind != JsonValueKind.Object || !r.TryGetProperty("method", out var m) || m.ValueKind != JsonValueKind.String || !r.TryGetProperty("id", out var i)) return null;
            id = i.Clone();
            method = m.GetString() ?? "";
            if (r.TryGetProperty("params", out var p)) pars = p.Clone();
        }
        catch (JsonException)
        {
            return null;
        }
        object? result = null;
        (int code, string message)? error = null;
        switch (method)
        {
            case "initialize":
                result = new
                {
                    protocolVersion = Str(pars, "protocolVersion") ?? "2025-06-18",
                    capabilities = new { tools = new { } },
                    serverInfo = new { name = Server, version = typeof(BoardMcpHandler).Assembly.GetName().Version?.ToString(3) ?? "1.0.0" },
                };
                break;
            case "ping":
                result = new { };
                break;
            case "tools/list":
                result = new { tools = BoardMcpToolDefinitions.All };
                break;
            case "tools/call":
                string name = Str(pars, "name") ?? "";
                if (!BoardMcpPolicy.IsTool(name))
                {
                    error = (-32602, "Unknown tool: " + name);
                    break;
                }
                var args = pars.TryGetProperty("arguments", out var a) ? a : default;
                var (text, isError) = await Call(name, args, ct).ConfigureAwait(false);
                result = new { content = new[] { new { type = "text", text } }, isError };
                break;
            default:
                error = (-32601, "Method not found: " + method);
                break;
        }
        return error is { } e
            ? JsonSerializer.Serialize(new { jsonrpc = "2.0", id, error = new { code = e.code, message = e.message } }, Json)
            : JsonSerializer.Serialize(new { jsonrpc = "2.0", id, result }, Json);
    }

    private async Task<(string text, bool isError)> Call(string tool, JsonElement a, CancellationToken ct)
    {
        try
        {
            object payload = tool switch
            {
                BoardMcpPolicy.ListTool => new { boards = await policy.List(ct).ConfigureAwait(false) },
                BoardMcpPolicy.ReadTool => await policy.Read(Str(a, "boardId"), ct).ConfigureAwait(false),
                BoardMcpPolicy.AddTool => await policy.Add(Str(a, "boardId"), Str(a, "batchId"), Entries<BoardMcpNewItem>(a, "items"), ct).ConfigureAwait(false),
                BoardMcpPolicy.UpdateTool => await policy.Update(Str(a, "boardId"), Str(a, "batchId"), Entries<BoardMcpUpdate>(a, "updates"), ct).ConfigureAwait(false),
                BoardMcpPolicy.DeleteTool => await policy.Delete(Str(a, "boardId"), Str(a, "batchId"), Ids(a, "itemIds"), Bool(a, "deleteBoard"), Bool(a, "clearAll"), ct).ConfigureAwait(false),
                BoardMcpPolicy.ExportTool => new { fileName = await policy.Export(Str(a, "boardId"), Str(a, "frameId"), ct).ConfigureAwait(false), boardId = Str(a, "boardId") },
                BoardMcpPolicy.LabListTool => new { sessions = await policy.LabList(ct).ConfigureAwait(false) },
                BoardMcpPolicy.LabAddTool => await policy.AddLabResults(Str(a, "boardId"), Str(a, "batchId"), Str(a, "sessionId"), ct).ConfigureAwait(false),
                BoardMcpPolicy.UiTool => await policy.Ui(Str(a, "boardId"), Str(a, "batchId"), Str(a, "surfaceId"), Str(a, "target"), Str(a, "title"),
                    Num(a, "x"), Num(a, "y"), Num(a, "w"), Str(a, "frameId"), Str(a, "program"), Str(a, "patch"), Property(a, "state"), Bool(a, "delete"), ct).ConfigureAwait(false),
                BoardMcpPolicy.UiLibraryTool => policy.UiLibrary(),
                BoardMcpPolicy.UiEventsTool => await policy.UiEvents(Str(a, "boardId"), Str(a, "surfaceId"), Num(a, "waitSeconds"), ct).ConfigureAwait(false),
                _ => throw new BoardMcpException("Unknown tool: " + tool),
            };
            // a board_ui whose program failed changed nothing: its result carries the errors to fix and resend
            return (JsonSerializer.Serialize(payload, Json), payload is BoardMcpUiResult { Errors.Count: > 0 });
        }
        catch (BoardMcpException e)
        {
            return (e.Message, true);
        }
        catch (JsonException)
        {
            return ("The arguments do not match the tool's input schema.", true);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            Log.Error(tool, e); // its message may name local files: logged, not sent
            return ("Bloom could not do this on the board.", true);
        }
    }

    private static JsonElement? Property(JsonElement a, string name) =>
        a.ValueKind == JsonValueKind.Object && a.TryGetProperty(name, out var v) && v.ValueKind != JsonValueKind.Null ? v : null;

    private static string? Str(JsonElement a, string name) =>
        Property(a, name) is { ValueKind: JsonValueKind.String } v ? v.GetString() : null;

    private static double? Num(JsonElement a, string name) => Property(a, name) switch
    {
        null => null,
        { ValueKind: JsonValueKind.Number } v => v.GetDouble(),
        _ => throw new BoardMcpException(name + " must be a number."),
    };

    private static bool Bool(JsonElement a, string name) => Property(a, name) switch
    {
        null => false,
        { ValueKind: JsonValueKind.True } => true,
        { ValueKind: JsonValueKind.False } => false,
        _ => throw new BoardMcpException(name + " must be true or false."),
    };

    /// A list of ids; empty when left out.
    private static List<string> Ids(JsonElement a, string name)
    {
        if (Property(a, name) is not { } v) return [];
        if (v.ValueKind != JsonValueKind.Array) throw new BoardMcpException(name + " must be a list of ids.");
        var ids = new List<string>();
        foreach (var item in v.EnumerateArray())
            ids.Add(item.ValueKind == JsonValueKind.String ? item.GetString()! : throw new BoardMcpException(name + " must be a list of ids."));
        return ids;
    }

    private static List<T> Entries<T>(JsonElement a, string name) where T : class
    {
        if (Property(a, name) is not { ValueKind: JsonValueKind.Array } v) throw new BoardMcpException(name + " must be a list.");
        var entries = new List<T>();
        foreach (var item in v.EnumerateArray())
            entries.Add((item.ValueKind == JsonValueKind.Object ? item.Deserialize<T>(Json) : null) ?? throw new BoardMcpException(name + " must hold objects."));
        return entries;
    }
}
