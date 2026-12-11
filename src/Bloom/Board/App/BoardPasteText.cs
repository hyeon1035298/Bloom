using System;

namespace Bloom.Board.App;

/// Pasted text turned into a Markdown card's fields: the first line that holds anything is the title, what follows it
/// the body.
internal static class BoardPasteText
{
    /// Longest title kept; a longer first line is cut here and also stays whole at the top of the body.
    public const int TitleMax = 80;

    /// The title and body for `text`; null when it holds nothing but blank space.
    public static (string Title, string Body)? Split(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        string[] lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        int first = Array.FindIndex(lines, l => !string.IsNullOrWhiteSpace(l));
        string line = lines[first].Trim();
        int start = first + 1;
        while (start < lines.Length && string.IsNullOrWhiteSpace(lines[start])) start++;
        string body = start < lines.Length ? string.Join('\n', lines, start, lines.Length - start).TrimEnd() : "";
        if (line.Length <= TitleMax) return (line, body);
        int cut = TitleMax;
        if (char.IsHighSurrogate(line[cut - 1])) cut--; // never half a character
        string title = line[..cut].TrimEnd() + "…";
        return (title, body.Length > 0 ? line + "\n" + body : line);
    }
}
