using System.Collections.Generic;
using System.Text;

namespace Bloom.Board.OpenUi;

/// Statement boundaries (spec/language.md, section 1.4), shared by the batch parser, the streaming parser and the edit
/// merge so the three agree byte for byte. A newline ends a statement only at bracket depth zero, outside a string,
/// and when no ternary is open: one is open from its `?` until its `:` has an operand, and a next line starting with
/// `?` continues the statement too.
internal static class OpenUiStatements
{
    /// Closes an unterminated string (adding a backslash first when the text ends mid-escape) and then the open
    /// brackets in reverse order. A closing bracket that does not match the innermost open one is left alone.
    public static (string Text, bool Incomplete) AutoClose(string input)
    {
        var stack = new List<char>();
        char quote = '\0';
        bool escaped = false;
        foreach (char c in input)
        {
            if (escaped)
            {
                escaped = false;
                continue;
            }
            if (quote != '\0')
            {
                if (c == '\\') escaped = true;
                else if (c == quote) quote = '\0';
                continue;
            }
            switch (c)
            {
                case '"':
                case '\'':
                    quote = c;
                    break;
                case '(':
                case '[':
                case '{':
                    stack.Add(c);
                    break;
                case ')' when stack.Count > 0 && stack[^1] == '(':
                case ']' when stack.Count > 0 && stack[^1] == '[':
                case '}' when stack.Count > 0 && stack[^1] == '{':
                    stack.RemoveAt(stack.Count - 1);
                    break;
            }
        }
        if (quote == '\0' && stack.Count == 0) return (input, false);
        var sb = new StringBuilder(input);
        if (quote != '\0')
        {
            if (escaped) sb.Append('\\');
            sb.Append(quote);
        }
        for (int i = stack.Count - 1; i >= 0; i--) sb.Append(stack[i] switch { '(' => ')', '[' => ']', _ => '}' });
        return (sb.ToString(), true);
    }

    /// Splits tokens into `name = expression` statements. A line without that shape is skipped.
    public static List<OpenUiRawStatement> Split(IReadOnlyList<OpenUiToken> tokens)
    {
        var statements = new List<OpenUiRawStatement>();
        int pos = 0, count = tokens.Count;
        while (pos < count)
        {
            while (pos < count && tokens[pos].Kind == OpenUiTokenKind.Newline) pos++;
            if (pos >= count || tokens[pos].Kind == OpenUiTokenKind.End) break;
            var name = tokens[pos];
            if (name.Kind is not (OpenUiTokenKind.Identifier or OpenUiTokenKind.TypeName or OpenUiTokenKind.StateName)
                || pos + 1 >= count || tokens[pos + 1].Kind != OpenUiTokenKind.Equals)
            {
                while (pos < count && tokens[pos].Kind is not (OpenUiTokenKind.Newline or OpenUiTokenKind.End)) pos++;
                continue;
            }
            pos += 2;
            var expr = new List<OpenUiToken>();
            var boundary = new Boundary();
            while (pos < count && tokens[pos].Kind != OpenUiTokenKind.End)
            {
                var kind = tokens[pos].Kind;
                if (kind == OpenUiTokenKind.Newline)
                {
                    if (boundary.Closed)
                    {
                        int peek = pos + 1;
                        while (peek < count && tokens[peek].Kind == OpenUiTokenKind.Newline) peek++;
                        if (peek >= count || tokens[peek].Kind != OpenUiTokenKind.Question) break;
                    }
                    pos++;
                    continue;
                }
                boundary.See(kind switch
                {
                    OpenUiTokenKind.LParen or OpenUiTokenKind.LBracket or OpenUiTokenKind.LBrace => '(',
                    OpenUiTokenKind.RParen or OpenUiTokenKind.RBracket or OpenUiTokenKind.RBrace => ')',
                    OpenUiTokenKind.Question => '?',
                    OpenUiTokenKind.Colon => ':',
                    _ => 'x',
                });
                expr.Add(tokens[pos++]);
            }
            if (expr.Count > 0)
            {
                int end = pos < count ? tokens[pos].Start : tokens[^1].Start;
                statements.Add(new OpenUiRawStatement(name.Text, name.Kind, expr, name.Start, end));
            }
        }
        return statements;
    }

    /// Scans prepared text from `from` and returns the ends of the statements its depth-zero newlines complete (each
    /// end is the offset just past the newline). The scan reads characters, not tokens, so a streaming parser can
    /// call it on every chunk; the boundaries it finds are the ones Split finds.
    public static List<int> CompletedEnds(string text, int from)
    {
        var ends = new List<int>();
        var boundary = new Boundary();
        char quote = '\0';
        bool escaped = false;
        for (int i = from; i < text.Length; i++)
        {
            char c = text[i];
            if (escaped)
            {
                escaped = false;
                continue;
            }
            if (quote != '\0')
            {
                if (c == '\\') escaped = true;
                else if (c == quote) quote = '\0';
                continue;
            }
            if (c is ' ' or '\t' or '\r') continue;
            if (c == '\n')
            {
                if (!boundary.Closed) continue;
                int peek = i + 1;
                while (peek < text.Length && text[peek] is ' ' or '\t' or '\r' or '\n') peek++;
                if (peek < text.Length && text[peek] == '?') continue;
                ends.Add(i + 1);
                continue;
            }
            if (c is '"' or '\'') quote = c;
            boundary.See(c switch
            {
                '(' or '[' or '{' => '(',
                ')' or ']' or '}' => ')',
                '?' => '?',
                ':' => ':',
                _ => 'x',
            });
        }
        return ends;
    }

    /// The bracket and ternary state of one statement. See takes '(' for an opening bracket, ')' for a closing one,
    /// '?', ':' or 'x' for anything else.
    private sealed class Boundary
    {
        private int _depth;
        private int _ternaries;
        private bool _elseEmpty;

        /// Whether a newline here would end the statement.
        public bool Closed => _depth <= 0 && _ternaries <= 0 && !_elseEmpty;

        public void See(char what)
        {
            bool closesTernary = false;
            switch (what)
            {
                case '(':
                    _depth++;
                    break;
                case ')':
                    if (_depth > 0) _depth--;
                    break;
                case '?':
                    if (_depth == 0) _ternaries++;
                    break;
                case ':':
                    // At depth zero a colon closes the innermost ternary; inside brackets it is an object key's.
                    if (_depth == 0 && _ternaries > 0)
                    {
                        _ternaries--;
                        closesTernary = true;
                    }
                    break;
            }
            _elseEmpty = closesTernary;
        }
    }
}
