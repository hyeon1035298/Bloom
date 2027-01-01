using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ai;

/// What a closed conversation needs for the lists. The JSON file is the only copy of the transcript.
internal sealed class ChatArchive(string file, string savedId, int count, string preview)
{
    public int Count => count;
    public string Preview => preview;

    public static ChatThread Read(string file)
    {
        if (!Json.IsBlocked(file))
        {
            try { return Scan(file, null, out _)!; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException) { }
        }
        // The regular loader handles old encodings, locks, recovery copies and the write guard.
        return Json.Load<ChatThread>(file);
    }

    public List<ChatMessage>? Open(string id)
    {
        var saved = Json.Load<ChatThread>(file);
        if (saved.Id == id && saved.Messages.Count == count) return saved.Messages;
        StoreIssue.Report(file);
        return null;
    }

    /// A worker searches only saved words. It never reads the live thread or retains the messages it searched.
    public string? Find(string words)
    {
        try
        {
            Scan(file, (words, savedId, count), out string? line);
            return line;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            return null; // a deletion can overtake a search
        }
    }

    private static ChatThread? Scan(string file, (string Words, string Id, int Count)? search, out string? line)
    {
        using var handle = File.OpenHandle(file, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        long size = RandomAccess.GetLength(handle);
        if (size > Array.MaxLength) throw new IOException("Chat file too large.");
        int length = (int)size;
        byte[] bytes = ArrayPool<byte>.Shared.Rent(length);
        try
        {
            Span<byte> json = bytes.AsSpan(0, length);
            for (int offset = 0; offset < length;)
            {
                int read = RandomAccess.Read(handle, json[offset..], offset);
                if (read == 0) throw new EndOfStreamException();
                offset += read;
            }
            if (json.StartsWith("\uFEFF"u8)) json = json[3..];
            if (!System.Text.Unicode.Utf8.IsValid(json)) throw new JsonException();
            var reader = new Utf8JsonReader(json);
            int count = 0;
            bool hasId = false, hasMessages = false;
            line = null;
            while (reader.Read())
            {
                if (reader.TokenType != JsonTokenType.PropertyName || reader.CurrentDepth != 1) continue;
                if (search is { } target && reader.ValueTextEquals("id"u8))
                {
                    if (hasId || !reader.Read() || reader.TokenType != JsonTokenType.String || !reader.ValueTextEquals(target.Id))
                        throw new JsonException();
                    hasId = true;
                    continue;
                }
                if (!reader.ValueTextEquals("messages"u8)) { reader.Skip(); continue; }
                if (hasMessages) throw new JsonException();
                hasMessages = true;
                if (!reader.Read() || reader.TokenType != JsonTokenType.StartArray) throw new JsonException();
                int start = (int)reader.BytesConsumed;
                Utf8JsonReader answer = default;
                while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
                {
                    if (reader.TokenType != JsonTokenType.StartObject) throw new JsonException();
                    count++;
                    bool assistant = false, role = false;
                    Utf8JsonReader text = default;
                    while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
                    {
                        if (reader.ValueTextEquals("role"u8))
                        {
                            if (role || !reader.Read() || reader.TokenType != JsonTokenType.String) throw new JsonException();
                            role = true;
                            assistant = reader.ValueTextEquals("assistant"u8);
                        }
                        else if (reader.ValueTextEquals("text"u8))
                        {
                            if (text.TokenType != JsonTokenType.None || !reader.Read() || reader.TokenType != JsonTokenType.String) throw new JsonException();
                            text = reader;
                        }
                        else reader.Skip();
                    }
                    if (search is { } query) line = ReadText(text, query.Words) ?? line;
                    else if (assistant) answer = text;
                }
                if (search is not null) continue; // the id can come after the transcript
                line = ReadText(answer, null);
                // Leave an empty array in the scratch buffer. The normal store contract reads all other fields,
                // even those after the transcript, and still rejects a duplicate messages property.
                var tail = json[(int)reader.TokenStartIndex..];
                tail.CopyTo(json[start..]);
                json = json[..(start + tail.Length)];
                break;
            }
            // Searching needs neither the title nor any settings. Match the same identity and length as Open.
            if (search is { } expected)
            {
                if (!hasId || count != expected.Count) line = null;
                return null;
            }
            var chat = JsonSerializer.Deserialize<ChatThread>(json, Json.StoreOptions) ?? throw new JsonException();
            if (count > 0) chat.Archive = new ChatArchive(file, chat.Id, count, line ?? "");
            return chat;
        }
        finally { ArrayPool<byte>.Shared.Return(bytes, clearArray: true); }
    }

    private static string? ReadText(Utf8JsonReader text, string? words)
    {
        if (text.TokenType == JsonTokenType.None) return null;
        char[] buffer = ArrayPool<char>.Shared.Rent(text.ValueSpan.Length);
        try
        {
            var value = buffer.AsSpan(0, text.CopyString(buffer));
            return words is null ? ChatSearch.Preview(value) : ChatSearch.InMessage(value, words);
        }
        finally { ArrayPool<char>.Shared.Return(buffer, clearArray: true); }
    }
}
