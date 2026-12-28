using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Bloom.Core;

/// What a Markdown table's cells hold, told from their text: numbers, and a column of percentages that bars can show.
internal static class MdShares
{
    /// A cell's words as they are written, their styles left out.
    public static string Words(List<MdSpan> cell) => string.Concat(cell.Select(s => s.Text)).Trim();

    /// The words a cell still being written will show: without marks not closed yet, which it reads as written until
    /// then, and without the address of a link that has not ended.
    public static string Unmarked(List<MdSpan> cell)
    {
        string words = Words(cell);
        int address = words.IndexOf("](", System.StringComparison.Ordinal);
        if (address >= 0) words = words[..address];
        return words.Replace("**", "").Replace("~~", "").Replace("`", "").Replace("[", "");
    }

    /// Whether every cell of column `c` under the header is a number, with a percent sign or without.
    public static bool Numbers(MdBlock table, int c) => Body(table).All(r => c < r.Count && Number(Words(r[c])) is not null) && table.Rows.Count > 1;

    /// The last column whose cells are all percentages from 0 to 100, and each row's (the header left out); null when no
    /// column is, or there is only one row and so nothing to compare.
    public static (int Column, double[] Shares)? Of(MdBlock table)
    {
        if (table.Rows.Count < 3) return null;
        for (int c = table.Cols - 1; c >= 0; c--)
        {
            var shares = Body(table).Select(r => c < r.Count ? Percent(Words(r[c])) : null).ToList();
            if (shares.All(s => s is not null)) return (c, shares.Select(s => s!.Value).ToArray());
        }
        return null;
    }

    private static IEnumerable<List<List<MdSpan>>> Body(MdBlock table) => table.Rows.Skip(1);

    // A percentage between zero and a hundred has no thousands separators.
    private static double? Percent(string words) =>
        words.EndsWith('%') && !words.Contains(',') && Number(words) is >= 0 and <= 100 and var share ? share : null;

    private static double? Number(string words) =>
        double.TryParse(words.EndsWith('%') ? words[..^1].TrimEnd() : words, NumberStyles.Number & ~NumberStyles.AllowTrailingSign, CultureInfo.InvariantCulture, out double n)
        && double.IsFinite(n) ? n : null;
}
