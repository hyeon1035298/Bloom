using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Bloom.Board.OpenUi;

/// Splits source text into tokens (spec/language.md, section 1.3). Lexing never fails: a character that matches no
/// rule is skipped, and an unterminated string runs to the end of the text.
internal static class OpenUiLexer
{
    public static List<OpenUiToken> Tokenize(string src)
    {
        var tokens = new List<OpenUiToken>();
        int i = 0, n = src.Length;
        while (i < n)
        {
            while (i < n && (src[i] == ' ' || src[i] == '\t' || src[i] == '\r')) i++;
            if (i >= n) break;
            char c = src[i];
            int start = i;
            char next = i + 1 < n ? src[i + 1] : '\0';

            if (c == '\n')
            {
                tokens.Add(new(OpenUiTokenKind.Newline, Start: i));
                i++;
                continue;
            }
            if (Single(c) is { } single)
            {
                tokens.Add(new(single, Start: i));
                i++;
                continue;
            }
            switch (c)
            {
                case '=':
                case '!':
                case '>':
                case '<':
                    bool withEquals = next == '=';
                    tokens.Add(new(Compare(c, withEquals), Start: i));
                    i += withEquals ? 2 : 1;
                    continue;
                case '&':
                case '|':
                    // A single & or | means && or ||.
                    tokens.Add(new(c == '&' ? OpenUiTokenKind.And : OpenUiTokenKind.Or, Start: i));
                    i += next == c ? 2 : 1;
                    continue;
                case '#':
                    while (i < n && src[i] != '\n') i++;
                    continue;
                case '/' when next == '/':
                    while (i < n && src[i] != '\n') i++;
                    continue;
                case '/':
                    tokens.Add(new(OpenUiTokenKind.Slash, Start: i));
                    i++;
                    continue;
                case '"':
                    tokens.Add(new(OpenUiTokenKind.String, DoubleQuoted(src, ref i), Start: start));
                    continue;
                case '\'':
                    tokens.Add(new(OpenUiTokenKind.String, SingleQuoted(src, ref i), Start: start));
                    continue;
            }
            if (c == '-' && !(IsDigit(next) && !AfterValue(tokens)))
            {
                tokens.Add(new(OpenUiTokenKind.Minus, Start: i));
                i++;
                continue;
            }
            if (IsDigit(c) || c == '-')
            {
                tokens.Add(new(OpenUiTokenKind.Number, Number: ReadNumber(src, ref i), Start: start));
                continue;
            }
            if (c == '$' && IsNameStart(next))
            {
                i++;
                while (i < n && IsNamePart(src[i])) i++;
                tokens.Add(new(OpenUiTokenKind.StateName, src[start..i], Start: start));
                continue;
            }
            if (IsNameStart(c))
            {
                while (i < n && IsNamePart(src[i])) i++;
                string word = src[start..i];
                tokens.Add(word switch
                {
                    "true" => new(OpenUiTokenKind.True, Start: start),
                    "false" => new(OpenUiTokenKind.False, Start: start),
                    "null" => new(OpenUiTokenKind.Null, Start: start),
                    _ => new(c is >= 'A' and <= 'Z' ? OpenUiTokenKind.TypeName : OpenUiTokenKind.Identifier, word, Start: start),
                });
                continue;
            }
            if (c == '@' && IsNameStart(next))
            {
                i++;
                int nameStart = i;
                while (i < n && IsNamePart(src[i])) i++;
                tokens.Add(new(OpenUiTokenKind.AtName, src[nameStart..i], Start: start));
                continue;
            }
            i++; // any other character (a `;`, an emoji) is skipped
        }
        tokens.Add(new(OpenUiTokenKind.End, Start: n));
        return tokens;
    }

    private static OpenUiTokenKind? Single(char c) => c switch
    {
        '(' => OpenUiTokenKind.LParen,
        ')' => OpenUiTokenKind.RParen,
        '[' => OpenUiTokenKind.LBracket,
        ']' => OpenUiTokenKind.RBracket,
        '{' => OpenUiTokenKind.LBrace,
        '}' => OpenUiTokenKind.RBrace,
        ',' => OpenUiTokenKind.Comma,
        ':' => OpenUiTokenKind.Colon,
        '.' => OpenUiTokenKind.Dot,
        '?' => OpenUiTokenKind.Question,
        '+' => OpenUiTokenKind.Plus,
        '*' => OpenUiTokenKind.Star,
        '%' => OpenUiTokenKind.Percent,
        _ => null,
    };

    private static OpenUiTokenKind Compare(char c, bool withEquals) => (c, withEquals) switch
    {
        ('=', true) => OpenUiTokenKind.EqualEqual,
        ('=', false) => OpenUiTokenKind.Equals,
        ('!', true) => OpenUiTokenKind.NotEqual,
        ('!', false) => OpenUiTokenKind.Not,
        ('>', true) => OpenUiTokenKind.GreaterEqual,
        ('>', false) => OpenUiTokenKind.Greater,
        ('<', true) => OpenUiTokenKind.LessEqual,
        _ => OpenUiTokenKind.Less,
    };

    /// Whether the previous token is a value, after which `-` subtracts. A `}` is not one: `{...} -2` reads the number.
    private static bool AfterValue(List<OpenUiToken> tokens) =>
        tokens.Count > 0 && tokens[^1].Kind is OpenUiTokenKind.Number or OpenUiTokenKind.String or OpenUiTokenKind.Identifier
            or OpenUiTokenKind.TypeName or OpenUiTokenKind.RParen or OpenUiTokenKind.RBracket or OpenUiTokenKind.True
            or OpenUiTokenKind.False or OpenUiTokenKind.Null or OpenUiTokenKind.StateName or OpenUiTokenKind.AtName;

    private static bool IsDigit(char c) => c is >= '0' and <= '9';

    public static bool IsNameStart(char c) => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or '_';

    public static bool IsNamePart(char c) => IsNameStart(c) || IsDigit(c);

    /// `-?[0-9]+(\.[0-9]+)?([eE][+-]?[0-9]+)?`; an `e` always starts an exponent, and a dot counts only before a
    /// digit. A number with a dangling exponent reads as 0 (implementation-defined in the spec).
    private static double ReadNumber(string src, ref int i)
    {
        int start = i, n = src.Length;
        if (src[i] == '-') i++;
        while (i < n && IsDigit(src[i])) i++;
        if (i + 1 < n && src[i] == '.' && IsDigit(src[i + 1]))
        {
            i++;
            while (i < n && IsDigit(src[i])) i++;
        }
        if (i < n && (src[i] == 'e' || src[i] == 'E'))
        {
            i++;
            if (i < n && (src[i] == '+' || src[i] == '-')) i++;
            while (i < n && IsDigit(src[i])) i++;
        }
        double value = OpenUiCoercion.StringToNumber(src[start..i]);
        return double.IsNaN(value) ? 0 : value;
    }

    /// A double-quoted string with JSON escapes. Raw newlines are kept; an escape JSON does not know keeps its
    /// character, and a `\u` cut short by the end of a streamed buffer keeps its text.
    private static string DoubleQuoted(string src, ref int i)
    {
        var sb = new StringBuilder();
        int n = src.Length;
        i++;
        while (i < n)
        {
            char c = src[i];
            if (c == '"')
            {
                i++;
                break;
            }
            if (c != '\\')
            {
                sb.Append(c);
                i++;
                continue;
            }
            if (i + 1 >= n)
            {
                i++;
                break;
            }
            char e = src[i + 1];
            i += 2;
            switch (e)
            {
                case 'n': sb.Append('\n'); break;
                case 't': sb.Append('\t'); break;
                case 'r': sb.Append('\r'); break;
                case 'b': sb.Append('\b'); break;
                case 'f': sb.Append('\f'); break;
                case 'u':
                    if (i + 4 <= n && int.TryParse(src.AsSpan(i, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int code))
                    {
                        sb.Append((char)code);
                        i += 4;
                    }
                    else
                    {
                        sb.Append("\\u");
                    }
                    break;
                default: sb.Append(e); break;
            }
            Guard(sb);
        }
        Guard(sb);
        return sb.ToString();
    }

    /// A single-quoted string: only \', \\, \n and \t are escapes; any other escaped character is kept as is.
    private static string SingleQuoted(string src, ref int i)
    {
        var sb = new StringBuilder();
        int n = src.Length;
        i++;
        while (i < n)
        {
            char c = src[i];
            if (c == '\'')
            {
                i++;
                break;
            }
            if (c == '\\')
            {
                i++;
                if (i < n)
                {
                    char e = src[i];
                    sb.Append(e switch { 'n' => '\n', 't' => '\t', _ => e });
                    i++;
                }
                continue;
            }
            sb.Append(c);
            i++;
        }
        Guard(sb);
        return sb.ToString();
    }

    private static void Guard(StringBuilder sb)
    {
        if (sb.Length > OpenUiLimits.MaxStringLength)
        {
            throw new OpenUiLimitException(OpenUiErrorCodes.SizeLimit,
                "A string is longer than " + OpenUiLimits.MaxStringLength.ToString(CultureInfo.InvariantCulture) + " characters");
        }
    }
}
