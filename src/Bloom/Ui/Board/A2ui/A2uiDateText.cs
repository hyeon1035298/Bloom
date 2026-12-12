using System;
using System.Globalization;

namespace Bloom.Ui.Board;

/// What a live card's DateTimeInput takes as typed, without a picker: a date (2026-12-12, also with . or / between the
/// parts), a time (14:30, 14:30:05) or both with a space or a T between, as enableDate and enableTime ask (neither set
/// reads as a date). A text that passes is written in ISO 8601 form (2026-12-12, 14:30, 2026-12-12T14:30); min and max
/// in the same form bound it, compared as far as both have parts.
internal static class A2uiDateText
{
    private static readonly string[] DateForms = ["yyyy-M-d", "yyyy.M.d", "yyyy/M/d"];
    private static readonly string[] TimeForms = ["H:mm", "H:mm:ss"];

    /// The example a box shows while empty and names when what was typed does not pass.
    public static string Example(bool date, bool time) => (date, time) switch
    {
        (true, true) => "2026-12-12 14:30",
        (false, true) => "14:30",
        _ => "2026-12-12",
    };

    /// `text` in ISO 8601 form, or null when it is not a date or time of the kind asked for. An empty text stays empty.
    public static string? Normalize(string text, bool date, bool time)
    {
        ArgumentNullException.ThrowIfNull(text);
        string t = text.Trim();
        if (t.Length == 0) return "";
        if (!date && !time) date = true;
        if (date && time)
        {
            int cut = t.IndexOfAny([' ', 'T']);
            if (cut <= 0) return null;
            return Day(t[..cut]) is { } day && Clock(t[(cut + 1)..].Trim()) is { } clock ? day + "T" + clock : null;
        }
        return date ? Day(t) : Clock(t);
    }

    /// -1, 0 or 1 as `value` comes before, with or after `bound`, both ISO 8601 of the same order (date first), compared
    /// over the parts both have; null when either is empty.
    public static int? Compare(string value, string? bound)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (value.Length == 0 || string.IsNullOrEmpty(bound)) return null;
        string b = bound.Replace(' ', 'T');
        int n = Math.Min(value.Length, b.Length);
        return Math.Sign(string.CompareOrdinal(value[..n], b[..n]));
    }

    private static string? Day(string text) =>
        DateTime.TryParseExact(text, DateForms, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
            ? day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            : null;

    private static string? Clock(string text)
    {
        if (!DateTime.TryParseExact(text, TimeForms, CultureInfo.InvariantCulture, DateTimeStyles.NoCurrentDateDefault, out var at)) return null;
        return at.ToString(at.Second == 0 ? "HH:mm" : "HH:mm:ss", CultureInfo.InvariantCulture);
    }
}
