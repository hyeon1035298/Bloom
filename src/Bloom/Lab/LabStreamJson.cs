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
