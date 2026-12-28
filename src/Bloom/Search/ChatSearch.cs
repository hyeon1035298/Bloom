using System;
using System.Text;

namespace Bloom.Search;

/// A chat found by its words: one line from the most recent message that has them.
internal static class ChatSearch
{
    public const int Width = 80;

    public static string Preview(ReadOnlySpan<char> answer) =>
        (answer.Length > Width ? string.Concat(answer[..Width], "…") : answer.ToString()).Replace('\n', ' ');

    public static bool LongEnough(string words)
    {
        int letters = 0;
        foreach (var rune in words.EnumerateRunes())
            if (!Rune.IsWhiteSpace(rune) && ++letters == 3) return true;
        return false;
    }

    public static string? Line(string[] messages, string words)
    {
        for (int i = messages.Length - 1; i >= 0; i--)
            if (InMessage(messages[i], words) is { } match) return match;
        return null;
    }

    public static string? InMessage(ReadOnlySpan<char> message, string words)
    {
        int at = message.IndexOf(words, StringComparison.OrdinalIgnoreCase);
        if (at < 0) return null;
        // Keep the match near the start even where the row has room for only a few words.
        const int lead = 16;
        int first = message[..at].LastIndexOfAny('\r', '\n') + 1;
        int start = Math.Max(first, at - Math.Clamp(Width - words.Length, 0, lead));
        if (start > first && char.IsLowSurrogate(message[start])) start--;
        var line = message[start..];
        int end = line.IndexOfAny('\r', '\n');
        if (end >= 0) line = line[..end];
        bool cut = line.Length > Width;
        if (cut) line = line[..(char.IsHighSurrogate(line[Width - 1]) ? Width - 1 : Width)];
        return string.Concat(start > first ? "…" : "", line.Trim(), cut ? "…" : "");
    }
}
