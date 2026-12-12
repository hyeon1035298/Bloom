using System;
using System.Text.Json;

namespace Bloom.Ai;

/// Reads the partial-message lines (type "stream_event") of `claude -p --output-format stream-json
/// --include-partial-messages`; the whole-message lines stay with the reader that already parses them.
internal static class ClaudeStreamJson
{
    /// The marker every partial-message line holds, checked before parsing (most lines are not one).
    public const string Marker = "\"stream_event\"";

    /// The piece on `line`, or null for any other line (a whole message, a block kind it does not draw, bad JSON).
    public static ClaudeStreamPiece? Read(string line)
    {
        if (string.IsNullOrEmpty(line) || !line.Contains(Marker, StringComparison.Ordinal)) return null;
        try
        {
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || Text(root, "type") != "stream_event"
                || !root.TryGetProperty("event", out var e) || e.ValueKind != JsonValueKind.Object) return null;
            int index = e.TryGetProperty("index", out var at) && at.ValueKind == JsonValueKind.Number && at.TryGetInt32(out int i) ? i : 0;
            switch (Text(e, "type"))
            {
                case "content_block_start" when e.TryGetProperty("content_block", out var block) && block.ValueKind == JsonValueKind.Object
                    && Text(block, "type") == "tool_use" && Text(block, "id") is { Length: > 0 } id && Text(block, "name") is { Length: > 0 } name:
                    return new ClaudeStreamPiece(ClaudeStreamPieceKind.ToolStart, index, Id: id, Tool: name);
                case "content_block_delta" when e.TryGetProperty("delta", out var delta) && delta.ValueKind == JsonValueKind.Object:
                    return Text(delta, "type") switch
                    {
                        "text_delta" when Text(delta, "text") is { } text => new ClaudeStreamPiece(ClaudeStreamPieceKind.TextDelta, index, Text: text),
                        "input_json_delta" when Text(delta, "partial_json") is { } json => new ClaudeStreamPiece(ClaudeStreamPieceKind.ToolInputDelta, index, Text: json),
                        _ => null,
                    };
                case "content_block_stop":
                    return new ClaudeStreamPiece(ClaudeStreamPieceKind.BlockEnd, index);
                default:
                    return null;
            }
        }
        catch (JsonException)
        {
            return null; // a line the CLI cut or a warning it printed
        }
    }

    /// The string property `name` of `element`; null when it is missing or not a string.
    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
