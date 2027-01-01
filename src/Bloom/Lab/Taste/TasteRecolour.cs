using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace Bloom.Lab;

/// A colour of a canvas written over with another wherever its file has the hex: `#rrggbb` in either case, and `#rgb`
/// where the colour has that short form.
internal static class TasteRecolour
{
    private const string End = "(?![0-9a-fA-F])";

    /// `text` with `to` for every `from` (both "#rrggbb"), and how many there were.
    public static (string Text, int Count) Replace(string text, string from, string to)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(from);
        string whole = from.TrimStart('#');
        string pattern = "#" + whole + End;
        if (whole.Length == 6 && Enumerable.Range(0, 3).All(i => char.ToLowerInvariant(whole[2 * i]) == char.ToLowerInvariant(whole[2 * i + 1])))
            pattern += $"|#{whole[0]}{whole[2]}{whole[4]}{End}";
        int count = 0;
        string next = Regex.Replace(text, pattern, _ =>
        {
            count++;
            return to;
        }, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return (next, count);
    }
}
