using System;
using System.Globalization;
using System.Text;

namespace Bloom.Board.OpenUi;

/// The JavaScript conversions OpenUI Lang requires every client to reproduce (spec/language.md, section 3.1):
/// ECMA-262 ToNumber for strings, IsLooselyEqual, Number::toString and String(x), plus ToBoolean, parseFloat and
/// Math.round. The language's own toNumber is ToNumber with NaN read as 0.
internal static class OpenUiCoercion
{
    /// ECMAScript WhiteSpace and LineTerminator, what String.prototype.trim and `\s` remove (code points written as
    /// numbers so the source holds no invisible characters).
    public static bool IsJsWhitespace(char c)
    {
        int x = c;
        return x is 0x20 or (>= 0x09 and <= 0x0D) or 0xA0 or 0x1680 or (>= 0x2000 and <= 0x200A)
            or 0x2028 or 0x2029 or 0x202F or 0x205F or 0x3000 or 0xFEFF;
    }

    public static string JsTrim(string s)
    {
        int a = 0, b = s.Length;
        while (a < b && IsJsWhitespace(s[a])) a++;
        while (b > a && IsJsWhitespace(s[b - 1])) b--;
        return s[a..b];
    }

    public static string JsTrimEnd(string s)
    {
        int b = s.Length;
        while (b > 0 && IsJsWhitespace(s[b - 1])) b--;
        return s[..b];
    }

    // Numbers

    /// ECMA-262 StringToNumber: blank is 0, hex/octal/binary literals without a sign, an optional sign before a
    /// decimal literal or Infinity, anything else NaN.
    public static double StringToNumber(string text)
    {
        string s = JsTrim(text);
        if (s.Length == 0) return 0;
        if (s.Length > 2 && s[0] == '0' && (s[1] | 0x20) is 'x' or 'o' or 'b')
        {
            int radix = (s[1] | 0x20) switch { 'x' => 16, 'o' => 8, _ => 2 };
            double value = 0;
            for (int i = 2; i < s.Length; i++)
            {
                int digit = DigitValue(s[i]);
                if (digit < 0 || digit >= radix) return double.NaN;
                value = value * radix + digit;
            }
            return value;
        }
        int pos = 0;
        bool negative = false;
        if (s[0] is '+' or '-')
        {
            negative = s[0] == '-';
            pos = 1;
        }
        string rest = s[pos..];
        if (rest == "Infinity") return negative ? double.NegativeInfinity : double.PositiveInfinity;
        if (rest.Length == 0 || DecimalPrefix(rest) != rest.Length) return double.NaN;
        double parsed = double.Parse(rest, NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent, CultureInfo.InvariantCulture);
        return negative ? -parsed : parsed;
    }

    /// ECMAScript parseFloat: the longest decimal literal (or Infinity) after leading whitespace, else NaN.
    public static double ParseFloat(string text)
    {
        int a = 0;
        while (a < text.Length && IsJsWhitespace(text[a])) a++;
        string s = text[a..];
        bool negative = false;
        if (s.Length > 0 && s[0] is '+' or '-')
        {
            negative = s[0] == '-';
            s = s[1..];
        }
        if (s.StartsWith("Infinity", StringComparison.Ordinal)) return negative ? double.NegativeInfinity : double.PositiveInfinity;
        int length = DecimalPrefix(s);
        if (length == 0) return double.NaN;
        double parsed = double.Parse(s[..length], NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent, CultureInfo.InvariantCulture);
        return negative ? -parsed : parsed;
    }

    /// Length of the decimal literal (`digits [. digits] [e[+-]digits]`, at least one mantissa digit) at the start of
    /// the text; an exponent counts only with its digits.
    private static int DecimalPrefix(string s)
    {
        int i = 0, digits = 0;
        while (i < s.Length && char.IsAsciiDigit(s[i]))
        {
            i++;
            digits++;
        }
        if (i < s.Length && s[i] == '.')
        {
            int j = i + 1;
            while (j < s.Length && char.IsAsciiDigit(s[j]))
            {
                j++;
                digits++;
            }
            if (digits > 0) i = j;
        }
        if (digits == 0) return 0;
        if (i < s.Length && (s[i] | 0x20) == 'e')
        {
            int j = i + 1;
            if (j < s.Length && s[j] is '+' or '-') j++;
            int expStart = j;
            while (j < s.Length && char.IsAsciiDigit(s[j])) j++;
            if (j > expStart) i = j;
        }
        return i;
    }

    private static int DigitValue(char c) => c switch
    {
        >= '0' and <= '9' => c - '0',
        >= 'a' and <= 'z' => c - 'a' + 10,
        >= 'A' and <= 'Z' => c - 'A' + 10,
        _ => -1,
    };

    /// ECMA-262 Number::toString(10): the shortest digits that read back as the same number, written plainly for
    /// exponents up to 21 and down to -6, otherwise as d.ddde+n.
    public static string NumberToString(double d)
    {
        if (double.IsNaN(d)) return "NaN";
        if (d == 0) return "0";
        if (double.IsInfinity(d)) return d > 0 ? "Infinity" : "-Infinity";
        if (d < 0) return "-" + NumberToString(-d);

        // .NET's round-trip format gives the shortest digits; only the layout differs from JavaScript.
        string r = d.ToString("R", CultureInfo.InvariantCulture);
        int e = r.IndexOf('E', StringComparison.Ordinal);
        int exponent = e < 0 ? 0 : int.Parse(r.AsSpan(e + 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
        string mantissa = e < 0 ? r : r[..e];
        int dot = mantissa.IndexOf('.', StringComparison.Ordinal);
        int intLength = dot < 0 ? mantissa.Length : dot;
        string digits = dot < 0 ? mantissa : mantissa.Remove(dot, 1);
        int n = intLength + exponent;
        int lead = 0;
        while (lead < digits.Length - 1 && digits[lead] == '0') lead++;
        digits = digits[lead..];
        n -= lead;
        digits = digits.TrimEnd('0');
        int k = digits.Length;

        if (k <= n && n <= 21) return digits + new string('0', n - k);
        if (0 < n && n <= 21) return digits[..n] + "." + digits[n..];
        if (-6 < n && n <= 0) return "0." + new string('0', -n) + digits;
        int exp = n - 1;
        string sign = exp < 0 ? "-" : "+";
        string tail = "e" + sign + Math.Abs(exp).ToString(CultureInfo.InvariantCulture);
        return k == 1 ? digits + tail : digits[0] + "." + digits[1..] + tail;
    }

    /// JavaScript Math.round: a half rounds up, toward positive infinity.
    public static double JsRound(double x)
    {
        if (double.IsNaN(x) || double.IsInfinity(x)) return x;
        double floor = Math.Floor(x);
        return x - floor >= 0.5 ? floor + 1 : floor;
    }

    // Values

    /// The language's toNumber: a number is itself, a string is parsed (NaN becomes 0), true is 1, the rest 0.
    public static double ToNumber(OpenUiValue value)
    {
        switch (value.Kind)
        {
            case OpenUiValueKind.Number:
                return value.Number;
            case OpenUiValueKind.String:
                double n = StringToNumber(value.Text!);
                return double.IsNaN(n) ? 0 : n;
            case OpenUiValueKind.Boolean:
                return value.Boolean ? 1 : 0;
            default:
                return 0;
        }
    }

    /// ECMAScript ToBoolean.
    public static bool IsTruthy(OpenUiValue value) => value.Kind switch
    {
        OpenUiValueKind.Null => false,
        OpenUiValueKind.Boolean => value.Boolean,
        OpenUiValueKind.Number => value.Number != 0 && !double.IsNaN(value.Number),
        OpenUiValueKind.String => value.Text!.Length > 0,
        _ => true,
    };

    /// JavaScript typeof, for the schema's scalar type checks ("object" for null, arrays and components).
    public static string TypeOf(OpenUiValue value) => value.Kind switch
    {
        OpenUiValueKind.Boolean => "boolean",
        OpenUiValueKind.Number => "number",
        OpenUiValueKind.String => "string",
        _ => "object",
    };

    private static bool IsPrimitive(OpenUiValue v) => v.Kind is OpenUiValueKind.Null or OpenUiValueKind.Boolean or OpenUiValueKind.Number or OpenUiValueKind.String;

    /// Strict equality (===): primitives by value (NaN never equal), everything else by identity.
    public static bool StrictEquals(OpenUiValue a, OpenUiValue b)
    {
        if (a.Kind != b.Kind) return false;
        return a.Kind switch
        {
            OpenUiValueKind.Null => true,
            OpenUiValueKind.Boolean => a.Boolean == b.Boolean,
            OpenUiValueKind.Number => a.Number == b.Number,
            OpenUiValueKind.String => string.Equals(a.Text, b.Text, StringComparison.Ordinal),
            _ => ReferenceEquals(a, b),
        };
    }

    /// ECMA-262 IsLooselyEqual (==).
    public static bool LooselyEquals(OpenUiValue a, OpenUiValue b)
    {
        while (true)
        {
            if (a.Kind == b.Kind) return StrictEquals(a, b);
            if (a.IsNull || b.IsNull) return false;
            if (a.Kind == OpenUiValueKind.Number && b.Kind == OpenUiValueKind.String) return a.Number == StringToNumber(b.Text!);
            if (a.Kind == OpenUiValueKind.String && b.Kind == OpenUiValueKind.Number) return StringToNumber(a.Text!) == b.Number;
            if (a.Kind == OpenUiValueKind.Boolean)
            {
                a = OpenUiValue.Num(a.Boolean ? 1 : 0);
                continue;
            }
            if (b.Kind == OpenUiValueKind.Boolean)
            {
                b = OpenUiValue.Num(b.Boolean ? 1 : 0);
                continue;
            }
            // An object against a number or string compares its primitive form: an array's joined text, else "[object Object]".
            if (!IsPrimitive(a) && IsPrimitive(b))
            {
                a = OpenUiValue.Str(ToJsString(a));
                continue;
            }
            if (IsPrimitive(a) && !IsPrimitive(b))
            {
                b = OpenUiValue.Str(ToJsString(b));
                continue;
            }
            return false;
        }
    }

    /// JavaScript String(x): arrays join their items with commas (null items as ""), other objects are
    /// "[object Object]". Refuses a result longer than MaxStringLength.
    public static string ToJsString(OpenUiValue value)
    {
        switch (value.Kind)
        {
            case OpenUiValueKind.Null:
                return "null";
            case OpenUiValueKind.Boolean:
                return value.Boolean ? "true" : "false";
            case OpenUiValueKind.Number:
                return NumberToString(value.Number);
            case OpenUiValueKind.String:
                return value.Text!;
            case OpenUiValueKind.Array:
                var sb = new StringBuilder();
                for (int i = 0; i < value.Items.Count; i++)
                {
                    if (i > 0) sb.Append(',');
                    var item = value.Items[i];
                    if (!item.IsNull) sb.Append(ToJsString(item));
                    CheckLength(sb.Length);
                }
                return sb.ToString();
            default:
                return "[object Object]";
        }
    }

    /// Refuses a string past MaxStringLength, so a few doubling concatenations cannot fill memory.
    public static void CheckLength(int length)
    {
        if (length > OpenUiLimits.MaxStringLength)
        {
            throw new OpenUiLimitException(OpenUiErrorCodes.SizeLimit,
                "A string is longer than " + OpenUiLimits.MaxStringLength.ToString(CultureInfo.InvariantCulture) + " characters");
        }
    }
}
