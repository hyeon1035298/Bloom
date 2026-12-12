using System;
using System.Globalization;
using System.Text;

namespace Bloom.Board.App;

/// Reads top-level fields of a JSON object whose text is still coming (a tool call's arguments, piece by piece), without
/// waiting for the closing brace: a field nested inside another value never counts.
internal static class PartialJsonField
{
    /// The top-level string field `key` of `json` as far as it has come; null when it has not begun or is not a string.
    /// Escapes are decoded; one cut off at the end (a lone backslash, a short \u, the first half of a surrogate pair)
    /// is left out until the rest comes.
    public static PartialJsonText? String(string json, string key)
    {
        ArgumentNullException.ThrowIfNull(json);
        int at = ValueOf(json, key);
        if (at < 0 || at >= json.Length || json[at] != '"') return null;
        var value = new StringBuilder();
        bool closed = ReadString(json, at, value) >= 0;
        return new PartialJsonText(value.ToString(), closed);
    }

    /// The top-level number field `key` of `json`, once the number is whole (a comma, brace or space came after it, so
    /// `4` of a `418` still coming is not read as 4); null before, or when it is not a number.
    public static double? Number(string json, string key)
    {
        ArgumentNullException.ThrowIfNull(json);
        int at = ValueOf(json, key);
        if (at < 0) return null;
        int end = at;
        while (end < json.Length && IsNumberChar(json[end])) end++;
        if (end == at || end >= json.Length || !IsValueEnd(json[end])) return null;
        return double.TryParse(json.AsSpan(at, end - at), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent,
            CultureInfo.InvariantCulture, out double number) && double.IsFinite(number) ? number : null;
    }

    /// Where the value of top-level `key` begins (its first character, which may be past the end when only the colon has
    /// come); -1 when the key has not come, the text is not an object, or it breaks off before the key.
    private static int ValueOf(string json, string key)
    {
        int i = SkipSpace(json, 0);
        if (i >= json.Length || json[i] != '{') return -1;
        i++;
        var name = new StringBuilder();
        while (true)
        {
            i = SkipSpace(json, i);
            if (i >= json.Length || json[i] != '"') return -1; // the end, the closing brace, or not JSON
            name.Clear();
            i = ReadString(json, i, name);
            if (i < 0) return -1;
            i = SkipSpace(json, i);
            if (i >= json.Length || json[i] != ':') return -1;
            i = SkipSpace(json, i + 1);
            if (name.Equals(key.AsSpan())) return i;
            i = SkipValue(json, i);
            if (i < 0) return -1;
            i = SkipSpace(json, i);
            if (i >= json.Length || json[i] != ',') return -1;
            i++;
        }
    }

    /// Decodes the string whose opening quote is at `at` into `into`; the index after its closing quote, or -1 when the
    /// text ends first (`into` then holds what came, without an escape cut off at the end).
    private static int ReadString(string json, int at, StringBuilder into)
    {
        int i = at + 1;
        while (i < json.Length)
        {
            char c = json[i];
            if (c == '"') return i + 1;
            if (c != '\\')
            {
                into.Append(c);
                i++;
                continue;
            }
            if (i + 1 >= json.Length) return -1;
            char e = json[i + 1];
            if (e != 'u')
            {
                into.Append(e switch
                {
                    'n' => '\n',
                    'r' => '\r',
                    't' => '\t',
                    'b' => '\b',
                    'f' => '\f',
                    _ => e, // \" \\ \/ (and anything else, as itself)
                });
                i += 2;
                continue;
            }
            if (Hex(json, i + 2) is not { } unit) return -1;
            if (char.IsHighSurrogate(unit) && LowHalfAt(json, i + 6) is var pair && pair != false)
            {
                // the two halves go in together, so half a character never shows
                if (pair is null) return -1;
                into.Append(unit).Append((char)Hex(json, i + 8)!);
                i += 12;
                continue;
            }
            into.Append(unit);
            i += 6;
        }
        return -1;
    }

    /// Whether a \u escape of a low surrogate starts at `at`: true, false, or null while the text ends before it can tell.
    private static bool? LowHalfAt(string json, int at)
    {
        if (at >= json.Length) return null;
        if (json[at] != '\\') return false;
        if (at + 1 >= json.Length) return null;
        if (json[at + 1] != 'u') return false;
        if (at + 6 > json.Length) return null;
        return Hex(json, at + 2) is { } low && char.IsLowSurrogate(low);
    }

    /// The index after the string whose opening quote is at `at`, without decoding it; -1 when the text ends first.
    private static int SkipString(string json, int at)
    {
        for (int i = at + 1; i < json.Length; i++)
        {
            if (json[i] == '\\') i++;
            else if (json[i] == '"') return i + 1;
        }
        return -1;
    }

    /// The UTF-16 unit of the four hex digits at `at`; null when they have not all come or are not hex.
    private static char? Hex(string json, int at) =>
        at + 4 <= json.Length && ushort.TryParse(json.AsSpan(at, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ushort unit)
            ? (char)unit
            : null;

    /// The index after the value at `at` (a string, number, literal, object or array); -1 when the text ends inside it.
    private static int SkipValue(string json, int at)
    {
        if (at >= json.Length) return -1;
        char c = json[at];
        if (c == '"') return SkipString(json, at);
        if (c is '{' or '[')
        {
            int depth = 0;
            int i = at;
            while (i < json.Length)
            {
                char d = json[i];
                if (d == '"')
                {
                    i = SkipString(json, i);
                    if (i < 0) return -1;
                    continue;
                }
                if (d is '{' or '[') depth++;
                else if (d is '}' or ']' && --depth == 0) return i + 1;
                i++;
            }
            return -1;
        }
        int end = at;
        while (end < json.Length && !IsValueEnd(json[end])) end++;
        return end < json.Length && end > at ? end : -1; // a number or literal is whole only once something follows it
    }

    private static int SkipSpace(string json, int i)
    {
        while (i < json.Length && json[i] is ' ' or '\t' or '\r' or '\n') i++;
        return i;
    }

    private static bool IsNumberChar(char c) => c is (>= '0' and <= '9') or '-' or '+' or '.' or 'e' or 'E';

    private static bool IsValueEnd(char c) => c is ',' or '}' or ']' or ' ' or '\t' or '\r' or '\n';
}
