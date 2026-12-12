using System;
using System.Globalization;
using System.Text;
using Bloom.Board.OpenUi;

namespace Bloom.Board.Charts;

/// The words charts and tables show for numbers: ASCII `,` and `.` whatever the user's culture, so a card reads the
/// same on every screen (and in the web viewer).
internal static class ChartNumbers
{
    /// Above this a number is written without fraction digits.
    private const double FractionLimit = 1e13;

    /// An integer with thousands separators; any other number rounded to at most two decimals (halves away from zero,
    /// trailing zeros dropped); "" when it is not a finite number.
    public static string Value(double v)
    {
        if (!double.IsFinite(v)) return "";
        if (Math.Floor(v) == v && Math.Abs(v) <= 9007199254740991d)
            return v == 0 ? "0" : (v < 0 ? "-" : "") + Thousands(((long)Math.Abs(v)).ToString(CultureInfo.InvariantCulture));

        double abs = Math.Abs(v);
        if (abs < FractionLimit)
        {
            long cents = (long)Math.Floor(abs * 100 + 0.5 + 1e-9);
            if (cents == 0) return "0";
            string sign = v < 0 ? "-" : "";
            string head = Thousands((cents / 100).ToString(CultureInfo.InvariantCulture));
            long frac = cents % 100;
            if (frac == 0) return sign + head;
            if (frac % 10 == 0) return sign + head + "." + (frac / 10).ToString(CultureInfo.InvariantCulture);
            return sign + head + "." + (frac < 10 ? "0" : "") + frac.ToString(CultureInfo.InvariantCulture);
        }
        double rounded = ChartGeometry.Round(abs);
        if (rounded == 0) return "0";
        string digits = rounded >= 1e21 ? OpenUiCoercion.NumberToString(rounded) : rounded.ToString("F0", CultureInfo.InvariantCulture);
        return (v < 0 ? "-" : "") + Thousands(digits);
    }

    /// `part / total` as a whole number of percent with "%" ("0%" when `total` is 0 or less, "" when not finite).
    public static string Percent(double part, double total = 1)
    {
        if (!double.IsFinite(part) || !double.IsFinite(total)) return "";
        if (total <= 0) return "0%";
        double pct = Math.Floor(Math.Abs(part) / total * 100 + 0.5 + 1e-9);
        return pct == 0 ? "0%" : (part < 0 ? "-" : "") + OpenUiCoercion.NumberToString(pct) + "%";
    }

    /// Thousands separators in a string of digits; anything else stays as it is.
    private static string Thousands(string digits)
    {
        foreach (char c in digits)
            if (c is < '0' or > '9') return digits;
        var sb = new StringBuilder();
        for (int i = 0; i < digits.Length; i++)
        {
            if (i > 0 && (digits.Length - i) % 3 == 0) sb.Append(',');
            sb.Append(digits[i]);
        }
        return sb.ToString();
    }
}
