using System;
using System.Collections.Generic;

namespace Bloom.Ui;

/// Lines of a page that stand in two columns: `Count` of them from the page's line `First` on, the first `Left` in the left
/// column and the others beside them. Says where an arrow goes from one.
internal readonly record struct PairedLines(int First, int Left, int Count)
{
    private bool Has(int line) => line >= First && line < First + Count;

    private int Tall(int column) => column == 0 ? Left : Count - Left;

    private (int Column, int Row) Place(int line) => line - First < Left ? (0, line - First) : (1, line - First - Left);

    /// The line at that place, or the nearest one there is.
    private int At(int column, int row)
    {
        if (Tall(column) == 0) column = 1 - column;
        return First + (column == 0 ? 0 : Left) + Math.Clamp(row, 0, Tall(column) - 1);
    }

    /// The line under `line` (`d` 1) or over it (-1): along its column, from there into the same column of the next of
    /// `all`, else to the page's line after or before them all, which may be past its ends.
    public static int Along(IReadOnlyList<PairedLines> all, int line, int d)
    {
        int column = 0, next = line + d;
        foreach (var pair in all)
        {
            if (!pair.Has(line)) continue;
            (column, int row) = pair.Place(line);
            if (row + d >= 0 && row + d < pair.Tall(column)) return next;
            next = d > 0 ? pair.First + pair.Count : pair.First - 1;
        }
        foreach (var pair in all)
            if (pair.Has(next)) return pair.At(column, d > 0 ? 0 : pair.Count);
        return next;
    }

    /// The line beside `line` at its right (`d` 1) or left (-1); null: it stands in no two columns, or there is none.
    public static int? Across(IReadOnlyList<PairedLines> all, int line, int d)
    {
        foreach (var pair in all)
            if (pair.Has(line) && pair.Place(line) is var (column, row) && column + d is 0 or 1 && pair.Tall(column + d) > 0) return pair.At(column + d, row);
        return null;
    }
}
