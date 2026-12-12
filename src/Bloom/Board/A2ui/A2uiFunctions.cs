using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Bloom.Board.A2ui;

/// The value functions of the basic catalog (required, regex, length, numeric, email, formatNumber, formatCurrency,
/// formatDate, pluralize, and, or, not) and of the board catalog (aggregate), on resolved arguments. formatString
/// lives in A2uiBinding (it evaluates), the action functions (openUrl, setValue, toggleValue, copyText) in
/// A2uiAction (they run only from a user action). Validation functions return a ValidationResult ({"valid": ...}).
internal static partial class A2uiFunctions
{
    private const string EmailMessage = "Please enter a valid email address (e.g. user@example.com).";

    [GeneratedRegex(@"^[+-]?(?:[0-9]+\.?[0-9]*|\.[0-9]+)(?:[eE][+-]?[0-9]+)?$")]
    private static partial Regex DecimalNumber();

    [GeneratedRegex(@"^[a-zA-Z0-9._%+-]+@[a-zA-Z0-9.-]+\.[a-zA-Z]{2,}$")]
    private static partial Regex Email();

    [GeneratedRegex(@"^(\d{4})-(\d{2})-(\d{2})(?:[T ](\d{2}):(\d{2})(?::(\d{2})(?:\.(\d{1,9}))?)?)?(Z|[+-]\d{2}:?\d{2})?$")]
    private static partial Regex IsoDate();

    [GeneratedRegex("yyyy|yy|MMMM|MMM|MM|M|EEEE|E|dd|d|HH|H|hh|h|mm|ss|a")]
    private static partial Regex DateToken();

    /// Runs `name` on resolved arguments; a function this renderer has no implementation of is an expression error.
    public static JsonNode? Invoke(string name, JsonObject args, A2uiScope scope) => name switch
    {
        "required" => Result(IsPresent(args["value"])),
        "regex" => Regex(args),
        "length" => Length(args),
        "numeric" => Numeric(args),
        "email" => Email().IsMatch(A2uiJson.ToText(args["value"]))
            ? Result(true)
            : new JsonObject { ["valid"] = false, ["code"] = "INVALID_EMAIL", ["message"] = EmailMessage, ["severity"] = "error" },
        "formatNumber" => FormatNumber(args, scope.FormatCulture),
        "formatCurrency" => FormatCurrency(args, scope.FormatCulture),
        "formatDate" => FormatDate(args, scope.FormatCulture),
        "pluralize" => Pluralize(args, scope.FormatCulture),
        "and" => JsonValue.Create(Values(args, "And").All(A2uiBinding.ToBool)),
        "or" => JsonValue.Create(Values(args, "Or").Any(A2uiBinding.ToBool)),
        "not" => JsonValue.Create(!A2uiBinding.ToBool(args["value"])),
        "aggregate" => Aggregate(args),
        _ => throw new A2uiException(A2uiErrorKind.Expression, $"Function '{name}' has no implementation in this renderer."),
    };

    private static JsonObject Result(bool valid) => new() { ["valid"] = valid };

    private static bool IsPresent(JsonNode? value) => A2uiJson.KindOf(value) switch
    {
        JsonValueKind.Null or JsonValueKind.Undefined => false,
        JsonValueKind.String => value!.GetValue<string>().Length > 0,
        JsonValueKind.Array => value!.AsArray().Count > 0,
        _ => true,
    };

    private static JsonObject Regex(JsonObject args)
    {
        string pattern = A2uiJson.AsString(args["pattern"]) ?? throw new A2uiException(A2uiErrorKind.Expression, "regex needs a string pattern.");
        return Result(A2uiRegexGuard.Test(pattern, A2uiJson.ToText(args["value"])) == true);
    }

    private static JsonObject Length(JsonObject args)
    {
        var value = args["value"];
        int length = value switch
        {
            JsonArray list => list.Count,
            null => 0,
            _ => A2uiRegexGuard.CountCodePoints(A2uiJson.ToText(value)),
        };
        bool ok = (!A2uiJson.TryNumber(args["min"], out double min) || length >= min) && (!A2uiJson.TryNumber(args["max"], out double max) || length <= max);
        return Result(ok);
    }

    private static JsonObject Numeric(JsonObject args)
    {
        if (!TryNumber(args["value"], out double value) || !double.IsFinite(value)) return Result(false);
        bool ok = (!A2uiJson.TryNumber(args["min"], out double min) || value >= min) && (!A2uiJson.TryNumber(args["max"], out double max) || value <= max);
        return Result(ok);
    }

    /// A number from a JSON number, a boolean (1 or 0) or a decimal string (surrounding white space allowed; no
    /// hex, underscores, Infinity or NaN).
    public static bool TryNumber(JsonNode? value, out double number)
    {
        number = 0;
        switch (A2uiJson.KindOf(value))
        {
            case JsonValueKind.Number:
                return A2uiJson.TryNumber(value, out number);
            case JsonValueKind.True:
                number = 1;
                return true;
            case JsonValueKind.False:
                return true;
            case JsonValueKind.String:
                string text = A2uiFormatString.TrimSpace(value!.GetValue<string>());
                return DecimalNumber().IsMatch(text) && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out number);
            default:
                return false;
        }
    }

    private static List<JsonNode?> Values(JsonObject args, string label)
    {
        if (args["values"] is not JsonArray list || list.Count < 2)
        {
            throw new A2uiException(A2uiErrorKind.Expression, $"{label}Function requires at least 2 values");
        }
        return list.ToList();
    }

    private static int? Decimals(JsonObject args, string name)
    {
        var node = args["decimals"];
        if (node is null) return null;
        if (!A2uiJson.TryNumber(node, out double d)) throw new A2uiException(A2uiErrorKind.Expression, $"{name} needs a number of decimals.");
        return (int)Math.Clamp(d, 0, 20);
    }

    private static string Number(double value, int? decimals, bool grouping, CultureInfo culture)
    {
        string integer = grouping ? "#,##0" : "0";
        string format = decimals is int d ? (d == 0 ? integer : integer + "." + new string('0', d)) : integer + ".###";
        return value.ToString(format, culture);
    }

    private static JsonNode FormatNumber(JsonObject args, CultureInfo culture)
    {
        int? decimals = Decimals(args, "formatNumber");
        if (!TryNumber(args["value"], out double value) || !double.IsFinite(value)) return "";
        bool grouping = args["grouping"] is not { } g || A2uiBinding.ToBool(g);
        return Number(value, decimals, grouping, culture);
    }

    /// Symbols for the common currencies in English; others are written as their code and a space.
    private static string CurrencyPrefix(string code) => code switch
    {
        "USD" => "$",
        "EUR" => "€",
        "GBP" => "£",
        "JPY" => "¥",
        "KRW" => "₩",
        "CNY" => "CN¥",
        "INR" => "₹",
        "CAD" => "CA$",
        "AUD" => "A$",
        _ => code + " ",
    };

    private static JsonNode FormatCurrency(JsonObject args, CultureInfo culture)
    {
        int decimals = Decimals(args, "formatCurrency") ?? 2;
        if (!TryNumber(args["value"], out double value) || !double.IsFinite(value)) return "";
        string code = (A2uiJson.AsString(args["currency"]) ?? "USD").ToUpperInvariant();
        string number = Number(Math.Abs(value), decimals, grouping: true, culture);
        return (value < 0 ? "-" : "") + CurrencyPrefix(code) + number;
    }

    private static JsonNode FormatDate(JsonObject args, CultureInfo culture)
    {
        string text = A2uiJson.ToText(args["value"]);
        string format = A2uiJson.AsString(args["format"]) ?? "yyyy-MM-dd";
        if (text.Length == 0) return "";
        var match = IsoDate().Match(text);
        if (!match.Success) return "";
        DateTime local;
        TimeSpan? offset = null;
        try
        {
            int Part(int i) => match.Groups[i].Success ? int.Parse(match.Groups[i].Value, CultureInfo.InvariantCulture) : 0;
            local = new DateTime(Part(1), Part(2), Part(3), Part(4), Part(5), Part(6), DateTimeKind.Unspecified);
            if (match.Groups[7].Success) local = local.AddTicks(long.Parse(match.Groups[7].Value.PadRight(7, '0')[..7], CultureInfo.InvariantCulture));
            string zone = match.Groups[8].Value;
            if (zone == "Z") offset = TimeSpan.Zero;
            else if (zone.Length > 0)
            {
                string digits = zone.Replace(":", "", StringComparison.Ordinal);
                var span = new TimeSpan(int.Parse(digits[1..3], CultureInfo.InvariantCulture), int.Parse(digits[3..5], CultureInfo.InvariantCulture), 0);
                offset = digits[0] == '-' ? -span : span;
            }
        }
        catch (ArgumentOutOfRangeException)
        {
            return "";
        }
        if (format == "ISO")
        {
            var utc = local - (offset ?? TimeSpan.Zero);
            return utc.ToString("yyyy-MM-dd'T'HH:mm:ss.fff", CultureInfo.InvariantCulture) + "Z";
        }
        var names = culture.DateTimeFormat;
        return DateToken().Replace(format, m => m.Value switch
        {
            "yyyy" => local.Year.ToString(CultureInfo.InvariantCulture),
            "yy" => (local.Year % 100).ToString("00", CultureInfo.InvariantCulture),
            "MMMM" => names.GetMonthName(local.Month),
            "MMM" => names.GetAbbreviatedMonthName(local.Month),
            "MM" => local.Month.ToString("00", CultureInfo.InvariantCulture),
            "M" => local.Month.ToString(CultureInfo.InvariantCulture),
            "EEEE" => names.GetDayName(local.DayOfWeek),
            "E" => names.GetAbbreviatedDayName(local.DayOfWeek),
            "dd" => local.Day.ToString("00", CultureInfo.InvariantCulture),
            "d" => local.Day.ToString(CultureInfo.InvariantCulture),
            "HH" => local.Hour.ToString("00", CultureInfo.InvariantCulture),
            "H" => local.Hour.ToString(CultureInfo.InvariantCulture),
            "hh" => (local.Hour % 12 == 0 ? 12 : local.Hour % 12).ToString("00", CultureInfo.InvariantCulture),
            "h" => (local.Hour % 12 == 0 ? 12 : local.Hour % 12).ToString(CultureInfo.InvariantCulture),
            "mm" => local.Minute.ToString("00", CultureInfo.InvariantCulture),
            "ss" => local.Second.ToString("00", CultureInfo.InvariantCulture),
            _ => local.Hour < 12 ? "AM" : "PM",
        });
    }

    private static JsonNode Pluralize(JsonObject args, CultureInfo culture)
    {
        double value = TryNumber(args["value"], out double n) ? n : double.NaN;
        string category;
        if (value == 0 && args.ContainsKey("zero")) category = "zero";
        else if (value == 1 && args.ContainsKey("one")) category = "one";
        else if (value == 2 && args.ContainsKey("two")) category = "two";
        else if (!double.IsFinite(value)) category = "other";
        else category = PluralCategory(value, culture);
        var chosen = args[category] ?? args["other"];
        return chosen is null ? "" : A2uiJson.ToText(chosen);
    }

    /// The CLDR plural category for cardinal numbers: languages without plural forms (Korean, Japanese, Chinese)
    /// always use other; the rest use the English rule (one for exactly 1).
    private static string PluralCategory(double value, CultureInfo culture) => culture.TwoLetterISOLanguageName switch
    {
        "ko" or "ja" or "zh" => "other",
        _ => value == 1 ? "one" : "other",
    };

    /// count, sum, avg, min or max of a list, with the Foundation catalog's arguments. `field` reads that key of each
    /// item (count then counts items whose field is true); true and false are 1 and 0; `weightField` multiplies each
    /// value by the item's weight, and avg with it is the weighted average. An empty list gives 0 (count, sum) or null.
    private static JsonNode? Aggregate(JsonObject args)
    {
        string op = A2uiJson.AsString(args["op"]) ?? "count";
        string? field = A2uiJson.AsString(args["field"]);
        string? weightField = A2uiJson.AsString(args["weightField"]);
        var items = args["items"] switch
        {
            JsonArray list => list.ToList(),
            JsonObject map => map.Select(e => e.Value).ToList(),
            _ => [],
        };
        JsonNode? Read(JsonNode? item, string? key) => key is null ? item : (item as JsonObject)?[key];
        if (op == "count")
        {
            return A2uiJson.Number(items.Count(i => (field is null || A2uiBinding.ToBool(Read(i, field))) && (weightField is null || A2uiBinding.ToBool(Read(i, weightField)))));
        }
        var numbers = new List<(double Value, double Weight)>();
        foreach (var item in items)
        {
            if (!AggregateNumber(Read(item, field), out double value)) continue;
            double weight = 1;
            if (weightField is not null && !AggregateNumber(Read(item, weightField), out weight)) continue;
            numbers.Add((value, weight));
        }
        switch (op)
        {
            case "sum":
                return A2uiJson.Number(numbers.Sum(x => x.Value * x.Weight));
            case "avg":
                double total = numbers.Sum(x => x.Weight);
                return total == 0 ? null : A2uiJson.Number(numbers.Sum(x => x.Value * x.Weight) / total);
            case "min":
                return numbers.Count == 0 ? null : A2uiJson.Number(numbers.Min(x => x.Value * x.Weight));
            case "max":
                return numbers.Count == 0 ? null : A2uiJson.Number(numbers.Max(x => x.Value * x.Weight));
            default:
                throw new A2uiException(A2uiErrorKind.Expression, $"aggregate does not know the operation '{op}'.");
        }
    }

    /// A finite number for aggregate: a number, a numeric string, or a boolean as 1 or 0.
    private static bool AggregateNumber(JsonNode? value, out double number)
    {
        switch (A2uiJson.KindOf(value))
        {
            case JsonValueKind.True:
                number = 1;
                return true;
            case JsonValueKind.False:
                number = 0;
                return true;
            default:
                return TryNumber(value, out number) && double.IsFinite(number);
        }
    }

    /// The text of a hex colour (#RGB or #RRGGBB, upper case with '#'), or null when it is not one.
    public static string? NormalizeHex(string? text)
    {
        if (text is null) return null;
        string hex = text.Trim().TrimStart('#');
        if ((hex.Length != 3 && hex.Length != 6) || !hex.All(char.IsAsciiHexDigit)) return null;
        if (hex.Length == 3) hex = new StringBuilder().Append(hex[0], 2).Append(hex[1], 2).Append(hex[2], 2).ToString();
        return "#" + hex.ToUpperInvariant();
    }
}
