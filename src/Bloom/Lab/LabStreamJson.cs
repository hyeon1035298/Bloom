using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using Bloom.Ai;

namespace Bloom.Lab;

/// `claude -p --input-format stream-json --output-format stream-json`: the one user message that carries pictures and the
/// reading of the events that come back. Pure apart from reading the picture files.
internal static class LabStreamJson
{
    /// One user message as a stream-json input line (no line break): each picture file as a base64 image block, then the
    /// text. A file that is gone or not a picture is left out.
    public static string UserLine(string text, IEnumerable<string> images)
    {
        var content = new List<object>();
        foreach (string image in images)
            if (File.Exists(image) && Chats.ImageType(image) is { } type)
                content.Add(new { type = "image", source = new { type = "base64", media_type = type, data = Convert.ToBase64String(File.ReadAllBytes(image)) } });
        if (text.Length > 0) content.Add(new { type = "text", text }); // the API refuses an empty text block
        return JsonSerializer.Serialize(new { type = "user", message = new { role = "user", content = content.ToArray() } });
    }

    /// The answer in the events: the final `result` event's text, else (a run cut short) the text blocks of the last
    /// assistant message. `failed`: the result says the run ended in an error, `text` is then what it said.
    public static (string? text, bool failed) Result(string output)
    {
        string? result = null, lastAssistant = null;
        bool failed = false;
        foreach (string line in output.Split('\n'))
        {
            if (!line.TrimStart().StartsWith('{')) continue;
            try
            {
                using var doc = JsonDocument.Parse(line);
                var root = doc.RootElement;
                string type = root.TryGetProperty("type", out var t) ? t.GetString() ?? "" : "";
                if (type == "result")
                {
                    result = root.TryGetProperty("result", out var r) && r.ValueKind == JsonValueKind.String ? r.GetString() : null;
                    failed = root.TryGetProperty("is_error", out var e) && e.ValueKind == JsonValueKind.True;
                }
                else if (type == "assistant" && root.TryGetProperty("message", out var message) && AssistantText(message) is { Length: > 0 } text)
                    lastAssistant = text;
            }
            catch (JsonException)
            {
                /* a log line */
            }
        }
        return result is { Length: > 0 } ? (result, failed) : (lastAssistant, false);
    }

    /// A piece of the answer in one output line of `--include-partial-messages`: a `content_block_delta`'s text
    /// (`text_delta`) or thinking (`thinking_delta`), or an empty piece where a text or thinking block starts. Null for
    /// any other line.
    public static (bool thinking, string text)? Piece(string line)
    {
        if (!line.Contains("\"stream_event\"", StringComparison.Ordinal)) return null; // most lines, without parsing them
        try
        {
            using var doc = JsonDocument.Parse(line);
            if (!doc.RootElement.TryGetProperty("event", out var e) || !e.TryGetProperty("type", out var t)) return null;
            switch (t.GetString())
            {
                case "content_block_delta" when e.TryGetProperty("delta", out var delta) && delta.TryGetProperty("type", out var dt):
                    return dt.GetString() switch
                    {
                        "text_delta" when delta.TryGetProperty("text", out var text) => (false, text.GetString() ?? ""),
                        "thinking_delta" when delta.TryGetProperty("thinking", out var thought) => (true, thought.GetString() ?? ""),
                        _ => null,
                    };
                case "content_block_start" when e.TryGetProperty("content_block", out var block) && block.TryGetProperty("type", out var bt):
                    return bt.GetString() switch
                    {
                        "text" => (false, ""),
                        "thinking" or "redacted_thinking" => (true, ""),
                        _ => null,
                    };
                default:
                    return null;
            }
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string AssistantText(JsonElement message)
    {
        if (!message.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Array) return "";
        var text = new StringBuilder();
        foreach (var block in content.EnumerateArray())
            if (block.TryGetProperty("type", out var t) && t.GetString() == "text" && block.TryGetProperty("text", out var tx))
                text.Append(tx.GetString());
        return text.ToString();
    }
}
