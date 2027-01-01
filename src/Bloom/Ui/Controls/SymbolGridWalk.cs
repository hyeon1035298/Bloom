using System;
using System.Collections.Generic;

namespace Bloom.Ui;

/// Where the arrow keys go in grids of cells one under another (the emoji view's groups), all as many columns wide.
internal static class SymbolGridWalk
{
    /// From cell `cell` of grid `grid`, `dx` cells along or `dy` lines down; `column` is the one the keys go up and down
    /// in, kept past a line too short for it. `counts`: the cells of each grid, none of them empty. Left and right go
    /// on through the lines and the grids. One step past an end comes round to the other; more lines stop there.
    public static (int Grid, int Cell) Step(IReadOnlyList<int> counts, int columns, int grid, int cell, int column, int dx, int dy)
    {
        if (dx != 0) return Along(counts, grid, cell, dx);
        int lines = 0, at = 0;
        for (int g = 0; g < counts.Count; g++)
        {
            if (g == grid) at = lines + cell / columns;
            lines += Lines(counts[g], columns);
        }
        int to = at + dy;
        if (to < 0) to = dy == -1 ? lines - 1 : 0;
        else if (to >= lines) to = dy == 1 ? 0 : lines - 1;
        int into = 0;
        while (to >= Lines(counts[into], columns)) to -= Lines(counts[into++], columns);
        return (into, Math.Min(to * columns + column, counts[into] - 1));
    }

    private static (int, int) Along(IReadOnlyList<int> counts, int grid, int cell, int dx)
    {
        int all = 0, at = 0;
        for (int g = 0; g < counts.Count; g++)
        {
            if (g == grid) at = all + cell;
            all += counts[g];
        }
        int to = ((at + dx) % all + all) % all, into = 0;
        while (to >= counts[into]) to -= counts[into++];
        return (into, to);
    }

    public static int Lines(int count, int columns) => (count + columns - 1) / columns;
}
