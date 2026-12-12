using System;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Bloom.Board.A2ui;

/// The parser for formatString templates ("Hello ${/user/name}", "${formatNumber(value: /n, decimals: 2)}").
/// A template parses into parts: literal strings, numbers and booleans, {"path": p} bindings and
/// {"call": name, "args": {...}, "returnType": "any"} calls; `\${` stands for a literal "${". The shape matches the
/// protocol's shared test vectors. Bounds: MaxTemplateLength, MaxTemplateParts, MaxTemplateParseDepth.
internal static partial class A2uiFormatString
{
    [GeneratedRegex(@"^[+-]?(?:[0-9]+\.?[0-9]*|\.[0-9]+)(?:[eE][+-]?[0-9]+)?$")]
    private static partial Regex NumberLiteral();

    public static JsonArray Parse(string? input) => Parse(input, 0);

    private static JsonArray Parse(string? input, int depth)
    {
        if (depth > A2uiLimits.MaxTemplateParseDepth) throw Error("Max recursion depth reached in parse");
        if (input is not null && input.Length > A2uiLimits.MaxTemplateLength)
        {
            throw Error($"Expression template length ({input.Length}) exceeds maximum limit ({A2uiLimits.MaxTemplateLength})");
        }
        var parts = new JsonArray();
        if (string.IsNullOrEmpty(input)) return parts;
        if (!input.Contains("${", StringComparison.Ordinal))
        {
            parts.Add(input);
            return parts;
        }
        var s = new Scanner(input);
        while (!s.AtEnd)
        {
            if (parts.Count >= A2uiLimits.MaxTemplateParts) throw Error($"Expression parts count exceeds maximum limit ({A2uiLimits.MaxTemplateParts})");
            if (s.Matches("${"))
            {
                s.Pos += 2;
                var parsed = ParseExpression(Interpolation(s), depth + 1);
                if (parsed is not null && A2uiJson.AsString(parsed) is not { Length: 0 }) parts.Add(parsed);
            }
            else if (s.Matches("\\${"))
            {
                parts.Add("${");
                s.Pos += 3;
            }
            else
            {
                int start = s.Pos;
                while (!s.AtEnd && !s.Matches("${") && !s.Matches("\\${")) s.Pos++;
                parts.Add(input[start..s.Pos]);
            }
        }
        return MergeText(parts);
    }

    /// Joins neighbouring literal strings ("\${" and the text around it, text on both sides of a "${null}").
    private static JsonArray MergeText(JsonArray parts)
    {
        var merged = new JsonArray();
        foreach (var part in parts.ToList())
        {
            parts.Remove(part);
            if (A2uiJson.AsString(part) is { } text && merged.Count > 0 && A2uiJson.AsString(merged[^1]) is { } previous)
            {
                merged[^1] = previous + text;
            }
            else
            {
                merged.Add(part);
            }
        }
        return merged;
    }

    private static A2uiException Error(string message) => new(A2uiErrorKind.Expression, message);

    /// The text between "${" and its matching "}", skipping braces inside quoted strings.
    private static string Interpolation(Scanner s)
    {
        int start = s.Pos;
        int balance = 1;
        while (!s.AtEnd && balance > 0)
        {
            char c = s.Text[s.Pos++];
            if (c == '{') balance++;
            else if (c == '}') balance--;
            else if (c is '\'' or '"')
            {
                while (!s.AtEnd)
                {
                    char d = s.Text[s.Pos++];
                    if (d == '\\') s.Pos++;
                    else if (d == c) break;
                }
            }
        }
        if (balance > 0) throw Error("Unclosed interpolation: missing '}'");
        return s.Text[start..(s.Pos - 1)];
    }

    /// One expression inside "${...}"; null for an empty one or a JSON-null literal.
    private static JsonNode? ParseExpression(string expr, int depth)
    {
        expr = TrimSpace(expr);
        if (expr.Length == 0) return null;
        var s = new Scanner(expr);
        var result = Expression(s, depth);
        if (!s.AtEnd) throw Error($"Unexpected characters at end of expression: '{expr[s.Pos..]}'");
        return result;
    }

    private static JsonNode? Expression(Scanner s, int depth)
    {
        if (depth > A2uiLimits.MaxTemplateParseDepth) throw Error("Max recursion depth reached in parse");
        s.SkipSpace();
        if (s.AtEnd) return null;
        if (s.Matches("${"))
        {
            s.Pos += 2;
            return ParseExpression(Interpolation(s), depth + 1);
        }
        char c = s.Text[s.Pos];
        if (c is '\'' or '"') return StringLiteral(s);
        if (IsNumberStart(s)) return NumberLiteralAt(s);
        if (s.Keyword("true")) return JsonValue.Create(true);
        if (s.Keyword("false")) return JsonValue.Create(false);
        if (s.Keyword("null")) return null;
        string token = PathOrIdentifier(s);
        s.SkipSpace();
        if (!s.AtEnd && s.Text[s.Pos] == '(') return Call(token, s, depth);
        if (token.StartsWith('@')) throw Error($"Expected '(' after function name '{token}'");
        return token.Length == 0 ? null : new JsonObject { ["path"] = token };
    }

    private static string PathOrIdentifier(Scanner s)
    {
        int start = s.Pos;
        if (s.Text[s.Pos] == '@')
        {
            if (s.Pos + 1 >= s.Text.Length || !IsAsciiIdentifierStart(s.Text[s.Pos + 1]))
            {
                throw Error("Invalid identifier starting with '@' in expression");
            }
            s.Pos++;
            while (!s.AtEnd && (IsAsciiIdentifierStart(s.Text[s.Pos]) || char.IsAsciiDigit(s.Text[s.Pos]))) s.Pos++;
            return s.Text[start..s.Pos];
        }
        while (!s.AtEnd)
        {
            char c = s.Text[s.Pos];
            if (c is '/' or '.' or '-') s.Pos++;
            else if (A2uiNames.IsContinueAt(s.Text, s.Pos)) s.Pos += char.IsHighSurrogate(c) ? 2 : 1;
            else break;
        }
        return s.Text[start..s.Pos];
    }

    private static bool IsAsciiIdentifierStart(char c) => char.IsAsciiLetter(c) || c == '_';

    private static JsonObject Call(string name, Scanner s, int depth)
    {
        if (name.Length > 0 && !name.StartsWith('@') && !A2uiNames.IsIdentifier(name)) throw Error($"Invalid function name '{name}'");
        s.Pos++;
        s.SkipSpace();
        var args = new JsonObject();
        while (!s.AtEnd && s.Text[s.Pos] != ')')
        {
            string arg = ArgumentName(s);
            s.SkipSpace();
            if (s.AtEnd || s.Text[s.Pos] != ':') throw Error($"Expected ':' after argument name '{arg}' in function '{name}'");
            s.Pos++;
            if (arg.Length == 0) throw Error($"Expected argument name before ':' in function '{name}'");
            if (A2uiJson.IsForbiddenKey(arg)) throw Error($"The argument name '{arg}' is not allowed.");
            s.SkipSpace();
            args[arg] = Expression(s, depth + 1) ?? JsonValue.Create("");
            s.SkipSpace();
            if (!s.AtEnd && s.Text[s.Pos] == ',')
            {
                s.Pos++;
                s.SkipSpace();
            }
        }
        if (s.AtEnd || s.Text[s.Pos] != ')') throw Error($"Expected ')' after function arguments for '{name}'");
        s.Pos++;
        return new JsonObject { ["call"] = name, ["args"] = args, ["returnType"] = "any" };
    }

    private static string ArgumentName(Scanner s)
    {
        if (s.AtEnd || !Rune.TryGetRuneAt(s.Text, s.Pos, out var first) || !A2uiNames.IsStart(first)) return "";
        int start = s.Pos;
        s.Pos += first.Utf16SequenceLength;
        while (!s.AtEnd && A2uiNames.IsContinueAt(s.Text, s.Pos)) s.Pos += char.IsHighSurrogate(s.Text[s.Pos]) ? 2 : 1;
        return s.Text[start..s.Pos];
    }

    private static string StringLiteral(Scanner s)
    {
        char quote = s.Text[s.Pos++];
        var text = new StringBuilder();
        while (!s.AtEnd)
        {
            char c = s.Text[s.Pos++];
            if (c == '\\')
            {
                if (s.AtEnd) break;
                char next = s.Text[s.Pos++];
                text.Append(next switch { 'n' => '\n', 't' => '\t', 'r' => '\r', _ => next });
            }
            else if (c == quote)
            {
                return text.ToString();
            }
            else
            {
                text.Append(c);
            }
        }
        throw Error($"Unclosed string literal: missing closing {quote}");
    }

    private static bool IsNumberStart(Scanner s)
    {
        int at = s.Pos;
        if (s.Text[at] is '-' or '+') at++;
        if (at < s.Text.Length && char.IsAsciiDigit(s.Text[at])) return true;
        return at + 1 < s.Text.Length && s.Text[at] == '.' && char.IsAsciiDigit(s.Text[at + 1]);
    }

    private static JsonNode NumberLiteralAt(Scanner s)
    {
        int start = s.Pos;
        if (s.Text[s.Pos] is '-' or '+') s.Pos++;
        while (!s.AtEnd && (char.IsAsciiDigit(s.Text[s.Pos]) || s.Text[s.Pos] == '.')) s.Pos++;
        if (!s.AtEnd && s.Text[s.Pos] is 'e' or 'E')
        {
            s.Pos++;
            if (!s.AtEnd && s.Text[s.Pos] is '+' or '-') s.Pos++;
            while (!s.AtEnd && char.IsAsciiDigit(s.Text[s.Pos])) s.Pos++;
        }
        string text = s.Text[start..s.Pos];
        if (!NumberLiteral().IsMatch(text)) throw Error($"Invalid number literal: '{text}'");
        double value = double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
        if (!double.IsFinite(value)) throw Error($"Number literal is out of range: '{text}'");
        return A2uiJson.Number(value);
    }

    /// ECMAScript white space and line terminators, the set the protocol's parser trims and skips.
    public static bool IsSpace(char c) => (int)c switch
    {
        0x09 or 0x0A or 0x0B or 0x0C or 0x0D or 0x20 or 0xA0 or 0x1680 or 0x2028 or 0x2029 or 0x202F or 0x205F or 0x3000 or 0xFEFF => true,
        >= 0x2000 and <= 0x200A => true,
        _ => false,
    };

    public static string TrimSpace(string text)
    {
        int start = 0, end = text.Length;
        while (start < end && IsSpace(text[start])) start++;
        while (end > start && IsSpace(text[end - 1])) end--;
        return text[start..end];
    }

    private sealed class Scanner(string text)
    {
        public string Text { get; } = text;

        public int Pos { get; set; }

        public bool AtEnd => Pos >= Text.Length;

        public bool Matches(string expected) => Text.AsSpan(Pos).StartsWith(expected, StringComparison.Ordinal);

        public void SkipSpace()
        {
            while (!AtEnd && IsSpace(Text[Pos])) Pos++;
        }

        public bool Keyword(string keyword)
        {
            if (!Matches(keyword) || A2uiNames.IsContinueAt(Text, Pos + keyword.Length)) return false;
            Pos += keyword.Length;
            return true;
        }
    }
}
