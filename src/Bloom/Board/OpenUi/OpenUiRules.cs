using System;
using System.Linq;

namespace Bloom.Board.OpenUi;

/// Validation rules on input components (spec/language.md, section 5.4), given as an object such as
/// `{ required: true, email: true, maxLength: 80 }`. Rules run in the object's order and the first failing one gives
/// the field its error. Every rule except `required` skips an empty value; an unknown rule is ignored.
internal static class OpenUiRules
{
    private const string FieldValueKey = "value";

    /// The first failing rule's message, or null when the value passes every rule.
    public static string? Validate(OpenUiValue value, OpenUiValue rules)
    {
        if (rules.Kind != OpenUiValueKind.Object) return null;
        foreach (var (rule, arg) in rules.Fields)
        {
            // A rule set to false or null is off; true turns on a rule without an argument.
            if (arg.IsNull || (arg.Kind == OpenUiValueKind.Boolean && !arg.Boolean)) continue;
            if (Check(rule, value, arg) is { } message) return message;
        }
        return null;
    }

    private static string? Check(string rule, OpenUiValue value, OpenUiValue arg)
    {
        if (rule == "required") return Required(value);
        if (IsEmpty(value)) return null;
        string? text = value.AsString();
        switch (rule)
        {
            case "email":
                return text is not null && IsEmail(text) ? null : "Please enter a valid email";
            case "url":
                return text is not null && Uri.TryCreate(text, UriKind.Absolute, out var uri) && uri.Host.Length > 0 ? null : "Please enter a valid URL";
            case "numeric":
                bool numeric = value.Kind == OpenUiValueKind.Number ? !double.IsNaN(value.Number)
                    : text is not null && OpenUiCoercion.JsTrim(text).Length > 0 && !double.IsNaN(OpenUiCoercion.ParseFloat(text));
                return numeric ? null : "Must be a number";
            case "min":
            case "max":
                double n = value.Kind == OpenUiValueKind.Number ? value.Number : OpenUiCoercion.ParseFloat(OpenUiCoercion.ToJsString(value));
                if (double.IsNaN(n)) return null;
                double bound = Number(arg);
                if (rule == "min") return n >= bound ? null : "Must be at least " + OpenUiCoercion.NumberToString(bound);
                return n <= bound ? null : "Must be no more than " + OpenUiCoercion.NumberToString(bound);
            case "minLength":
            case "maxLength":
                if (text is null) return null;
                double length = Number(arg);
                if (rule == "minLength") return text.Length >= length ? null : $"Must be at least {OpenUiCoercion.NumberToString(length)} characters";
                return text.Length <= length ? null : $"Must be no more than {OpenUiCoercion.NumberToString(length)} characters";
            case "pattern":
                if (text is null || arg.AsString() is not { } pattern) return null;
                // A refused or invalid pattern, a value too long to test and a match that runs out of time all fail,
                // so a pattern the guard will not run never lets a value through.
                return OpenUiRegexGuard.Test(pattern, text) == true ? null : "Invalid format";
            default:
                return null;
        }
    }

    private static string? Required(OpenUiValue value)
    {
        if (IsEmpty(value)) return "This field is required";
        // A group of checkboxes is a map of booleans: at least one must be on.
        if (value.Kind == OpenUiValueKind.Object && value.Fields.Count > 0
            && value.Fields.Values.All(v => v.Kind == OpenUiValueKind.Boolean) && !value.Fields.Values.Any(v => v.Boolean))
        {
            return "At least one option is required";
        }
        return null;
    }

    /// Empty: null, "", an empty list, an object with no keys, or a form field `{ value }` whose value is empty.
    public static bool IsEmpty(OpenUiValue value) => value.Kind switch
    {
        OpenUiValueKind.Null => true,
        OpenUiValueKind.String => value.Text!.Length == 0,
        OpenUiValueKind.Array => value.Items.Count == 0,
        OpenUiValueKind.Object => value.Fields.Count == 0 || (value.Fields.ContainsKey(FieldValueKey) && IsEmpty(value.Field(FieldValueKey))),
        _ => false,
    };

    /// ECMAScript Number(arg) for a rule's argument.
    private static double Number(OpenUiValue arg) => arg.Kind switch
    {
        OpenUiValueKind.Number => arg.Number,
        OpenUiValueKind.String => OpenUiCoercion.StringToNumber(arg.Text!),
        OpenUiValueKind.Boolean => arg.Boolean ? 1 : 0,
        _ => double.NaN,
    };

    /// `^[^\s@]+@[^\s@]+\.[^\s@]+$`: no whitespace, one `@` with text before it, and a dot after it that has text on
    /// both sides.
    private static bool IsEmail(string text)
    {
        if (text.Any(OpenUiCoercion.IsJsWhitespace)) return false;
        int at = text.IndexOf('@', StringComparison.Ordinal);
        if (at <= 0 || text.IndexOf('@', at + 1) >= 0) return false;
        string domain = text[(at + 1)..];
        if (domain.Length < 3) return false;
        int dot = domain.IndexOf('.', 1);
        return dot > 0 && dot < domain.Length - 1;
    }
}
