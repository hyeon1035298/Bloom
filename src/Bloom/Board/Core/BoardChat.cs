using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using Bloom.Core;

namespace Bloom.Board.Core;

/// One team chat message kept with a shared board.
internal sealed record BoardChatMessage(string Id, string AuthorId, string AuthorNick, string Role, string Text, string? MentionItemId, long CreatedAt);

/// Append-only JSONL log (chat.jsonl) for team chat inside a board folder.
internal static class BoardChatLog
{
    public const string FileName = "chat.jsonl";
    public const int MaxMessages = 2000;
    public const int TrimHighWater = 2500;
    public const int MaxTextLength = 4000;
    public const int MaxIdLength = 64;
    public const int MaxNickLength = 32;

    private static readonly UTF8Encoding Utf8 = new(false);
    private static readonly object Gate = new();

    /// Reads every well-formed chat message in `boardDir`; skips blank or crash-truncated lines.
    public static List<BoardChatMessage> ReadAll(string boardDir)
    {
        ArgumentException.ThrowIfNullOrEmpty(boardDir);
        lock (Gate)
            return ReadAllUnsafe(Path.Combine(boardDir, FileName));
    }

    /// Appends `msg` to chat.jsonl if its Id is new, bounding all fields and trimming with hysteresis past TrimHighWater.
    public static bool Append(string boardDir, BoardChatMessage msg)
    {
        ArgumentException.ThrowIfNullOrEmpty(boardDir);
        ArgumentNullException.ThrowIfNull(msg);
        if (string.IsNullOrWhiteSpace(msg.Id)) throw new ArgumentException("A chat message needs an id.", nameof(msg));

        var cleaned = Clean(msg);
        string file = Path.Combine(boardDir, FileName);
        lock (Gate)
        {
            Directory.CreateDirectory(boardDir);
            var existing = ReadAllUnsafe(file);
            if (existing.Exists(m => string.Equals(m.Id, cleaned.Id, StringComparison.Ordinal))) return false;

            if (existing.Count >= TrimHighWater)
            {
                int skip = existing.Count - (MaxMessages - 1);
                var kept = existing.GetRange(skip, MaxMessages - 1);
                kept.Add(cleaned);
                var sb = new StringBuilder(kept.Count * 128);
                foreach (var item in kept)
                {
                    sb.Append(JsonSerializer.Serialize(item, BoardJson.Line));
                    sb.Append('\n');
                }
                AtomicFile.WriteBytes(file, Utf8.GetBytes(sb.ToString()), durable: false);
                return true;
            }

            bool needsLeadingNewline = FileEndsWithoutNewline(file);
            string line = (needsLeadingNewline ? "\n" : "") + JsonSerializer.Serialize(cleaned, BoardJson.Line) + "\n";
            using var stream = new FileStream(file, FileMode.Append, FileAccess.Write, FileShare.Read);
            byte[] bytes = Utf8.GetBytes(line);
            stream.Write(bytes, 0, bytes.Length);
            return true;
        }
    }

    /// Deletes the team chat history in `boardDir`.
    public static void Clear(string boardDir)
    {
        ArgumentException.ThrowIfNullOrEmpty(boardDir);
        string file = Path.Combine(boardDir, FileName);
        lock (Gate)
        {
            if (File.Exists(file)) File.Delete(file);
        }
    }

    public static BoardChatMessage Clean(BoardChatMessage msg)
    {
        ArgumentNullException.ThrowIfNull(msg);
        string text = ClampText((msg.Text ?? "").Trim(), MaxTextLength);
        return msg with
        {
            Id = ClampText(StripUnsafeChars(msg.Id ?? ""), MaxIdLength),
            AuthorId = ClampText(StripUnsafeChars(msg.AuthorId ?? ""), MaxIdLength),
            AuthorNick = CleanNick(msg.AuthorNick),
            Role = NormalizeRole(msg.Role),
            Text = text,
            MentionItemId = string.IsNullOrWhiteSpace(msg.MentionItemId) ? null : ClampText(StripUnsafeChars(msg.MentionItemId), MaxIdLength),
        };
    }

    private static string CleanNick(string? raw)
    {
        string cleaned = ClampText(StripUnsafeChars(raw ?? "").Trim(), MaxNickLength);
        return cleaned.Length > 0 ? cleaned : "Guest";
    }

    private static string NormalizeRole(string? role) => role switch
    {
        "host" or "edit" or "view" => role,
        _ => "view",
    };

    private static string StripUnsafeChars(string value)
    {
        var sb = new StringBuilder(value.Length);
        foreach (char c in value)
        {
            if (char.IsControl(c) || IsBidiControl(c)) continue;
            sb.Append(c);
        }
        return sb.ToString();
    }

    private static bool IsBidiControl(char c) =>
        c is >= '\u202A' and <= '\u202E'
        or >= '\u2066' and <= '\u2069'
        or '\u200E' or '\u200F' or '\u061C';

    private static string ClampText(string s, int maxLen)
    {
        if (s.Length <= maxLen) return s;
        int len = maxLen;
        if (len > 0 && char.IsHighSurrogate(s[len - 1])) len--;
        return s[..len];
    }

    private static List<BoardChatMessage> ReadAllUnsafe(string file)
    {
        var messages = new List<BoardChatMessage>();
        if (!File.Exists(file)) return messages;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(stream, Utf8);
        while (reader.ReadLine() is { } line)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            try
            {
                var parsed = JsonSerializer.Deserialize<BoardChatMessage>(line, BoardJson.Line);
                if (parsed is null || string.IsNullOrWhiteSpace(parsed.Id)) continue;
                var cleaned = Clean(parsed);
                if (cleaned.Id.Length == 0 || !seen.Add(cleaned.Id)) continue;
                messages.Add(cleaned);
            }
            catch (JsonException)
            {
                // skip a truncated trailing line or malformed entry
            }
        }
        return messages;
    }

    private static bool FileEndsWithoutNewline(string file)
    {
        if (!File.Exists(file)) return false;
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        if (stream.Length == 0) return false;
        stream.Seek(-1, SeekOrigin.End);
        return stream.ReadByte() != '\n';
    }
}
