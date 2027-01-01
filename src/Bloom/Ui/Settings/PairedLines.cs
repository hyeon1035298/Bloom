using System.Collections.Generic;

namespace Bloom.Ui;

/// Lines of a page that stand in two columns: from the page's line `First` on, `Rows` in the left column and then as many
/// beside them. Says where an arrow goes from one.
internal readonly record struct PairedLines(int First, int Rows)
{
    private int End => First + 2 * Rows;

    private bool Has(int line) => line >= First && line < End;

    private (int Column, int Row) Place(int line) => ((line - First) / Rows, (line - First) % Rows);

    private int At(int column, int row) => First + column * Rows + row;

    /// The line under `line` (`d` 1) or over it (-1): along its column, from there into the same column of the next of
    /// `all`, else to the page's line after or before them all, which may be past its ends.
    public static int Along(IReadOnlyList<PairedLines> all, int line, int d)
    {
        int column = 0, next = line + d;
        foreach (var pair in all)
        {
            if (!pair.Has(line)) continue;
            (column, int row) = pair.Place(line);
            if (row + d >= 0 && row + d < pair.Rows) return next;
            next = d > 0 ? pair.End : pair.First - 1;
        }
        foreach (var pair in all)
            if (pair.Has(next)) return pair.At(column, d > 0 ? 0 : pair.Rows - 1);
        return next;
    }

    /// The line beside `line` at its right (`d` 1) or left (-1); null: it stands in no two columns, or there is none.
    public static int? Across(IReadOnlyList<PairedLines> all, int line, int d)
    {
        foreach (var pair in all)
            if (pair.Has(line) && pair.Place(line) is var (column, row) && column + d is 0 or 1) return pair.At(column + d, row);
        return null;
    }
}
