using System;
using System.Collections.Generic;
using System.Text.Json;

namespace Bloom.Ai;

/// What PiWatch needs of one line in a pi or omp session file. A line can hold a whole file or a picture: it is walked
/// as bytes and only the short fields below are copied; of the conversation nothing but how the person's message opens.
internal struct PiEntry
{
    private const int Longest = 1024; // bytes of a field worth keeping: ids, names and folders are far shorter
    private const int LongestMessage = 64 << 10;
    private static readonly JsonReaderOptions Deep = new() { MaxDepth = 1024 }; // a tool's arguments can nest

    public string? Type, Id;
    public DateTime At; // the line's own time (UTC)

    // the header ("session"), the names ("title", "session_info") and the retry mark ("context_edit")
    public string? Title, Name, Source, TitleSource, Cwd, ParentSession, ParentSessionId, ContinuationOf, TargetId;
    public bool Dropped; // context_edit: the entry it points at is taken back

    // "message"
    public string? Role, StopReason, Attribution;
    public string? Opening; // the first words part of a person's message; null when too long or none
    public bool Synthetic;
    public List<(string Id, string Tool)>? Calls; // the tools an answer asks for

    // omp's own notes ("custom"), and the call a tool's result belongs to
    public string? CustomType, Call, Tool;

    /// False, and an empty entry, for a line that is no JSON object.
    public static bool TryRead(ReadOnlySpan<byte> line, out PiEntry entry)
    {
        entry = default;
        try
        {
            var json = new Utf8JsonReader(line, Deep);
            if (!json.Read() || json.TokenType != JsonTokenType.StartObject) return false;
            while (json.Read() && json.TokenType == JsonTokenType.PropertyName) entry.Field(ref json);
            return true;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException) // InvalidOperation: a name that isn't valid UTF-8
        {
            entry = default;
            return false;
        }
    }

    private void Field(ref Utf8JsonReader json)
    {
        if (json.ValueTextEquals("message"u8)) Inside(ref json, message: true);
        else if (json.ValueTextEquals("data"u8)) Inside(ref json, message: false);
        else if (json.ValueTextEquals("type"u8)) Type = Text(ref json);
        else if (json.ValueTextEquals("id"u8)) Id = Text(ref json);
        else if (json.ValueTextEquals("timestamp"u8))
        {
            json.Read();
            if (json.TokenType == JsonTokenType.String && json.TryGetDateTimeOffset(out var at)) At = at.UtcDateTime;
            else json.Skip();
        }
        else if (json.ValueTextEquals("title"u8)) Title = Text(ref json);
        else if (json.ValueTextEquals("name"u8)) Name = Text(ref json);
        else if (json.ValueTextEquals("source"u8)) Source = Text(ref json);
        else if (json.ValueTextEquals("titleSource"u8)) TitleSource = Text(ref json);
        else if (json.ValueTextEquals("cwd"u8)) Cwd = Text(ref json);
        else if (json.ValueTextEquals("parentSession"u8)) ParentSession = Text(ref json);
        else if (json.ValueTextEquals("parentSessionId"u8)) ParentSessionId = Text(ref json);
        else if (json.ValueTextEquals("continuationOf"u8)) ContinuationOf = Text(ref json);
        else if (json.ValueTextEquals("targetId"u8)) TargetId = Text(ref json);
        else if (json.ValueTextEquals("customType"u8)) CustomType = Text(ref json);
        else if (json.ValueTextEquals("replacement"u8))
        {
            json.Read();
            Dropped = json.TokenType == JsonTokenType.Null;
            json.Skip();
        }
        else Pass(ref json);
    }

    /// The fields of "message" or of a note's "data".
    private void Inside(ref Utf8JsonReader json, bool message)
    {
        json.Read();
        if (json.TokenType != JsonTokenType.StartObject)
        {
            json.Skip();
            return;
        }
        while (json.Read() && json.TokenType == JsonTokenType.PropertyName)
            if (json.ValueTextEquals("toolCallId"u8)) Call = Text(ref json);
            else if (json.ValueTextEquals("toolName"u8)) Tool = Text(ref json);
            else if (!message) Pass(ref json);
            else if (json.ValueTextEquals("role"u8)) Role = Text(ref json);
            else if (json.ValueTextEquals("stopReason"u8)) StopReason = Text(ref json);
            else if (json.ValueTextEquals("attribution"u8)) Attribution = Text(ref json);
            else if (json.ValueTextEquals("synthetic"u8))
            {
                json.Read();
                Synthetic = json.TokenType == JsonTokenType.True;
                json.Skip();
            }
            else if (json.ValueTextEquals("content"u8)) Parts(ref json);
            else Pass(ref json);
    }

    /// The tool calls among an answer's parts, or how a person's message opens.
    private void Parts(ref Utf8JsonReader json)
    {
        json.Read();
        if (json.TokenType != JsonTokenType.StartArray)
        {
            if (Role == "user") Opening = Value(ref json, LongestMessage);
            else json.Skip();
            return;
        }
        while (json.Read() && json.TokenType != JsonTokenType.EndArray)
        {
            if (json.TokenType != JsonTokenType.StartObject)
            {
                json.Skip();
                continue;
            }
            bool call = false;
            string? id = null, tool = null;
            while (json.Read() && json.TokenType == JsonTokenType.PropertyName)
                if (json.ValueTextEquals("type"u8))
                {
                    json.Read();
                    call = json.TokenType == JsonTokenType.String && json.ValueTextEquals("toolCall"u8);
                    json.Skip();
                }
                else if (json.ValueTextEquals("id"u8)) id = Text(ref json);
                else if (json.ValueTextEquals("name"u8)) tool = Text(ref json);
                else if (Role == "user" && Opening is null && json.ValueTextEquals("text"u8)) Opening = Text(ref json, LongestMessage);
                else Pass(ref json);
            if (call) (Calls ??= []).Add((id ?? "", tool ?? ""));
        }
    }

    private static string? Text(ref Utf8JsonReader json, int longest = Longest)
    {
        json.Read();
        return Value(ref json, longest);
    }

    private static string? Value(ref Utf8JsonReader json, int longest)
    {
        if (json.TokenType == JsonTokenType.String && json.ValueSpan.Length <= longest) return json.GetString();
        json.Skip();
        return null;
    }

    private static void Pass(ref Utf8JsonReader json)
    {
        json.Read();
        json.Skip();
    }
}
