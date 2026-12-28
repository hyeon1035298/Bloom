using System;

namespace Bloom.Core;

/// The columns a home block stands in among those laid out: the first, and how many side by side.
internal readonly record struct HomeCover(int First, int Count)
{
    /// Past its last column.
    public int End => First + Count;

    /// A block kept in column `column` and `span` columns wide, among `columns` of them: no wider than those are together,
    /// and moved left as far as it takes to stand inside them.
    public static HomeCover Of(int column, int span, int columns)
    {
        columns = Math.Max(1, columns);
        int count = Math.Clamp(span, 1, columns);
        return new HomeCover(Math.Clamp(column, 0, columns - count), count);
    }

    public bool Has(int column) => column >= First && column < End;

    /// Whether the two share a column, so that one of them stands above the other.
    public bool Meets(HomeCover other) => First < other.End && other.First < End;
}
