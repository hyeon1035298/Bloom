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

    /// How many of `pieces`, from the first, Join puts in at most `most` characters (at least one: a longer one is cut
    /// by the call as any text is).
    public static int Fitting(IReadOnlyList<string> pieces, int most)
    {
        int length = 0;
        for (int i = 0; i < pieces.Count; i++)
        {
            length += (i > 0 ? 1 : 0) + Marker(i + 1).Length + 1 + pieces[i].Trim().Length;
            if (length > most) return Math.Max(1, i);
        }
        return pieces.Count;
    }

    /// The answer cut back into `count` pieces; null unless it holds exactly markers 1 … count in order, each followed by
    /// some text (a piece dropped, merged or added means the pieces no longer match their places). Words before the first
    /// marker are left out.
    public static string[]? Split(string answer, int count)
    {
        var parts = Pieces(answer, count);
        return parts.Length > 0 && parts.All(p => p is not null) ? parts.Select(p => p!).ToArray() : null;
    }

    /// The answer cut back into `count` pieces as far as it holds them: piece n is the text under marker n when the
    /// marker after it is n + 1 (or, for the last, when none follows), so a dropped or merged marker costs only the pieces
    /// round it; the others are null (and all of them when `count` is 0).
    public static string?[] Pieces(string answer, int count)
    {
        var parts = new string?[Math.Max(0, count)];
        var marks = MarkerLine().Matches(answer);
        var given = new bool[parts.Length];
        for (int i = 0; i < marks.Count; i++)
        {
            if (!int.TryParse(marks[i].Groups[1].Value, out int n) || n < 1 || n > parts.Length) continue;
            bool again = given[n - 1];
            given[n - 1] = true;
            int next = i + 1 < marks.Count && int.TryParse(marks[i + 1].Groups[1].Value, out int m) ? m : 0;
            // a marker past the last piece after it: the piece may go on into it
            bool closed = i + 1 < marks.Count ? next == n + 1 && next <= parts.Length : n == parts.Length;
            int from = marks[i].Index + marks[i].Length;
            int to = i + 1 < marks.Count ? marks[i + 1].Index : answer.Length;
            string part = answer[from..to].Trim();
            // a number given twice is no one's piece
            parts[n - 1] = closed && !again && part.Length > 0 ? part : null;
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
