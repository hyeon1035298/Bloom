using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Bloom.Ai;

/// Several pieces of text translated in one call (제자리 번역: one piece a block of screen text): each piece goes in
/// under a marker of its number on a line of its own, the model keeps the markers, and the answer is cut back into
/// pieces at them. One call a reading, never one a block: every call counts against the user's plan.
internal static partial class TranslateSegments
{
    /// The marker before piece `n` (1-based): unlike anything screen text has, so a piece's own "[1]" is not taken for it.
    public static string Marker(int n) => $"[#{n}]";

    /// The pieces under their markers, in order.
    public static string Join(IReadOnlyList<string> pieces)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < pieces.Count; i++)
        {
            if (i > 0) sb.Append('\n');
            sb.Append(Marker(i + 1)).Append('\n').Append(pieces[i].Trim());
        }
        return sb.ToString();
    }

    /// The answer cut back into `count` pieces; null unless it holds exactly markers 1 … count in order, each followed by
    /// some text (a piece dropped, merged or added means the pieces no longer match their places). Words before the first
    /// marker are left out.
    public static string[]? Split(string answer, int count)
    {
        if (count <= 0) return null;
        var marks = MarkerLine().Matches(answer);
        if (marks.Count != count) return null;
        var parts = new string[count];
        for (int i = 0; i < count; i++)
        {
            if (!int.TryParse(marks[i].Groups[1].Value, out int n) || n != i + 1) return null;
            int from = marks[i].Index + marks[i].Length;
            int to = i + 1 < count ? marks[i + 1].Index : answer.Length;
            string part = answer[from..to].Trim();
            if (part.Length == 0) return null;
            parts[i] = part;
        }
        return parts;
    }

    /// The answer without its markers, for the window when it could not be cut into pieces.
    public static string Strip(string answer) =>
        string.Join("\n", MarkerLine().Replace(answer, "\n").Split('\n').Select(l => l.TrimEnd()).Where(l => l.Length > 0));

    // a marker at the start of a line, with or without the piece's text after it on the same line
    [GeneratedRegex(@"^[ \t]*\[#(\d+)\][ \t]*\r?\n?", RegexOptions.Multiline)]
    private static partial Regex MarkerLine();
}
