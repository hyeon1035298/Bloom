using System;
using System.Collections.Generic;
using System.Text;

namespace Bloom.Board.OpenUi;

/// Source preparation (spec/language.md, section 1.2): the content of a stored message's marker lines (spec/prompt.md,
/// section 7), the program out of markdown fences, comments stripped, whitespace trimmed. Every reader of program
/// text (batch, stream, merge) prepares it here, so they all see the same statements.
internal static class OpenUiText
{
    private const string MarkerPrefix = "]]>openui:";
    private const string ContentKind = "content";
    private const string EndKind = "end";
    private const string Fence = "```";
    private const string ScriptTag = "openui-js";

    /// The program text a client parses from what a host stored or a model sent.
    public static string Prepare(string input)
    {
        string content = OpenUiCoercion.JsTrim(MessageContent(input));
        return OpenUiCoercion.JsTrim(StripComments(StripFences(content)));
    }

    // Marker lines

    /// The body of the last `content` section, or the whole text when there is no content marker. A content marker
    /// in the middle of a line starts a new line there (a regenerated response written after a cut-off one).
    public static string MessageContent(string raw)
    {
        if (!raw.Contains("]]>", StringComparison.Ordinal)) return raw;
        string text = SplitRetries(raw);
        string[] lines = text.Split('\n');
        var sections = new List<(string? Kind, List<string> Lines)> { (null, []) };
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i];
            string? kind = MarkerKind(line.EndsWith('\r') ? line[..^1] : line);
            if (kind is null)
            {
                sections[^1].Lines.Add(line);
                continue;
            }
            // The newline (and its \r) before a marker is not part of the body.
            var body = sections[^1].Lines;
            if (body.Count > 0 && body[^1].EndsWith('\r')) body[^1] = body[^1][..^1];
            if (kind == EndKind)
            {
                if (i == lines.Length - 2 && lines[i + 1].Length == 0) break;
                continue;
            }
            sections.Add((kind, []));
        }
        int winner = Math.Max(0, sections.FindLastIndex(s => s.Kind == ContentKind));
        return string.Join("\n", sections[winner].Lines);
    }

    /// `]]>openui:kind` or `]]>openui:kind?attributes` on a whole line: the kind; anything else: null.
    private static string? MarkerKind(string line)
    {
        if (!line.StartsWith(MarkerPrefix, StringComparison.Ordinal)) return null;
        int i = MarkerPrefix.Length;
        while (i < line.Length && line[i] is >= 'a' and <= 'z') i++;
        if (i == MarkerPrefix.Length) return null;
        if (i < line.Length && line[i] != '?') return null;
        return line[MarkerPrefix.Length..i];
    }

    private static string SplitRetries(string raw)
    {
        const string content = MarkerPrefix + ContentKind;
        var sb = new StringBuilder(raw.Length + 8);
        for (int i = 0; i < raw.Length; i++)
        {
            sb.Append(raw[i]);
            if (raw[i] == '\n' || !raw.AsSpan(i + 1).StartsWith(content, StringComparison.Ordinal)) continue;
            int after = i + 1 + content.Length;
            bool ends = after >= raw.Length || raw[after] == '?' || raw[after] == '\n' || (raw[after] == '\r' && after + 1 < raw.Length && raw[after + 1] == '\n');
            if (ends) sb.Append('\n');
        }
        return sb.ToString();
    }

    // Fences

    /// Whether text starts a statement: optional whitespace, a name or $name, whitespace, then `=` not followed by `=`.
    public static bool StartsStatement(string text)
    {
        int i = 0;
        while (i < text.Length && OpenUiCoercion.IsJsWhitespace(text[i])) i++;
        if (i < text.Length && text[i] == '$') i++;
        if (i >= text.Length || !OpenUiLexer.IsNameStart(text[i])) return false;
        while (i < text.Length && OpenUiLexer.IsNamePart(text[i])) i++;
        while (i < text.Length && OpenUiCoercion.IsJsWhitespace(text[i])) i++;
        return i < text.Length && text[i] == '=' && (i + 1 >= text.Length || text[i + 1] != '=');
    }

    /// A fence line: optional spaces, three backticks, an optional tag, then the rest of the line. Null otherwise.
    private static (string Tag, string Code)? FenceLine(string line)
    {
        int i = 0;
        while (i < line.Length && line[i] is ' ' or '\t') i++;
        if (!line.AsSpan(i).StartsWith(Fence, StringComparison.Ordinal)) return null;
        i += Fence.Length;
        while (i < line.Length && line[i] is ' ' or '\t') i++;
        int tagStart = i;
        while (i < line.Length && (OpenUiLexer.IsNamePart(line[i]) || line[i] is '.' or '+' or '-')) i++;
        string tag = line[tagStart..i];
        while (i < line.Length && line[i] is ' ' or '\t') i++;
        string rest = line[i..];
        if (rest.EndsWith('\r')) rest = rest[..^1];
        return (tag, rest.TrimEnd(' ', '\t'));
    }

    /// Code on a fence opener's line (```openui root = ... or ```root = ...), or null.
    private static string? OpenerCode(string tag, string rest)
    {
        if (StartsStatement(rest)) return rest;
        if (tag.Length > 0 && rest.StartsWith('=') && !rest.StartsWith("==", StringComparison.Ordinal)) return tag + " " + rest;
        return null;
    }

    /// Whether a block's first code line, after blank and comment lines, starts a statement.
    private static bool StartsProgram(string block)
    {
        int pos = 0;
        while (true)
        {
            int j = pos;
            while (j < block.Length && OpenUiCoercion.IsJsWhitespace(block[j])) j++;
            bool comment = block.AsSpan(j).StartsWith("//", StringComparison.Ordinal) || (j < block.Length && block[j] == '#');
            int newline = comment ? block.IndexOf('\n', j) : -1;
            if (newline < 0) break;
            pos = newline + 1;
        }
        return StartsStatement(block[pos..]);
    }

    /// The program from markdown fences: every block joined when one starts a statement, else the text outside the
    /// blocks when it holds a statement. A block tagged openui-js is a script and skipped; a fence inside a
    /// double-quoted string is part of the string.
    public static string StripFences(string input)
    {
        if (!input.Contains(Fence, StringComparison.Ordinal)) return input;
        var blocks = new List<string>();
        var outside = new List<string>();
        List<string>? body = null;
        bool script = false;
        var scan = new CodeScan();
        foreach (string line in input.Split('\n'))
        {
            var fence = scan.Open ? null : FenceLine(line);
            if (fence is null)
            {
                if (script) continue;
                (body ?? outside).Add(line);
                // Inside a block every line is code; outside, only a statement and its continuation lines, so a
                // quote in prose such as 5" does not open a string.
                if (scan.Open || scan.Depth > 0 || body is not null || StartsStatement(line)) scan.Read(line);
                continue;
            }
            scan.Depth = 0; // a fence line ends any statement
            var (tag, rest) = fence.Value;
            if (body is not null)
            {
                if (!script) blocks.Add(string.Join("\n", body));
                body = null;
                script = false;
                continue;
            }
            if (rest.Contains(Fence, StringComparison.Ordinal)) continue; // inline code in prose
            string? code = OpenerCode(tag, rest);
            script = tag.Equals(ScriptTag, StringComparison.OrdinalIgnoreCase);
            body = code is null ? [] : [code];
        }
        if (body is not null && !script) blocks.Add(string.Join("\n", body)); // unterminated: runs to the end
        if (blocks.Exists(StartsProgram)) return string.Join("\n", blocks);
        bool unfenced = outside.Exists(StartsStatement);
        return unfenced || blocks.TrueForAll(b => OpenUiCoercion.JsTrim(b).Length == 0) ? string.Join("\n", outside) : string.Join("\n", blocks);
    }

    /// The string and bracket state of code read line by line: an open double-quoted string, and the bracket depth.
    private sealed class CodeScan
    {
        public bool Open { get; private set; }

        public int Depth { get; set; }

        public void Read(string line)
        {
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (Open)
                {
                    if (c == '\\') i++;
                    else if (c == '"') Open = false;
                }
                else if (c == '"') Open = true;
                else if (c is '(' or '[' or '{') Depth++;
                else if (c is ')' or ']' or '}' && Depth > 0) Depth--;
            }
        }
    }

    // Comments

    /// Strips `//` and `#` comments to the end of their line. Markers inside strings, even strings spanning lines,
    /// are not comments.
    public static string StripComments(string input)
    {
        char quote = '\0';
        string[] lines = input.Split('\n');
        for (int n = 0; n < lines.Length; n++)
        {
            string line = lines[n];
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (quote != '\0')
                {
                    if (c == '\\' && i + 1 < line.Length) i++;
                    else if (c == quote) quote = '\0';
                    continue;
                }
                if (c is '"' or '\'')
                {
                    quote = c;
                    continue;
                }
                if (c == '#' || (c == '/' && i + 1 < line.Length && line[i + 1] == '/'))
                {
                    lines[n] = OpenUiCoercion.JsTrimEnd(line[..i]);
                    break;
                }
            }
        }
        return string.Join("\n", lines);
    }
}
