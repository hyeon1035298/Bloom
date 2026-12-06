using System;
using System.Text.RegularExpressions;

namespace Bloom.Lab;

/// The AI's answer split into its parts: a short note, the whole `index.html` and the summary JSON (taste.md's reply format).
/// The file is taken from its doctype to its last `</html>` and the JSON from the braces after it, so the fences round them
/// and a model's habits around them do not matter.
internal sealed record TasteReply(string Note, string? Html, string? Json)
{
    private static readonly Regex Start = new(@"<!doctype\s+html|<html[\s>]", RegexOptions.IgnoreCase);
    private static readonly Regex Fence = new(@"^\s*`{3,}[a-z]*\s*$", RegexOptions.IgnoreCase | RegexOptions.Multiline);
    private const string End = "</html>";

    public static TasteReply Parse(string answer)
    {
        var start = Start.Match(answer);
        int end = answer.LastIndexOf(End, StringComparison.OrdinalIgnoreCase);
        if (!start.Success || end < start.Index)
            return new TasteReply(Clean(answer), null, Braces(answer));
        string after = answer[(end + End.Length)..];
        return new TasteReply(Clean(answer[..start.Index]), answer[start.Index..(end + End.Length)], Braces(after));
    }

    /// The text between the first `{` and the last `}`, or null.
    private static string? Braces(string text)
    {
        int open = text.IndexOf('{'), close = text.LastIndexOf('}');
        return open >= 0 && close > open ? text[open..(close + 1)] : null;
    }

    private static string Clean(string text) => Fence.Replace(text, "").Trim();
}
