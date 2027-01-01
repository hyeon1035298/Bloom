using System;
using System.Collections.Generic;

namespace Bloom.Core;

/// Where a page draws a block. An outer strip saved by an older version belongs to the block until it is sized.
internal readonly record struct HomeCell(string Key, HomeBox Box, double LeftStrip, double RightStrip)
{
    public static List<HomeCell> Read(HomePage page)
    {
        List<HomeCell> cells = [];
        var ends = new double[HomeGrid.Tracks];
        foreach (var p in page.Places)
        {
            double top = ends[p.X], bottom = top + p.Height + HomeGrid.Gap;
            double left = p.X + p.LeftShift, right = p.End + p.RightShift;
            var box = new HomeBox(p.X == 0 ? 0 : left, top, p.End == HomeGrid.Tracks ? HomeGrid.Tracks : right, bottom);
            cells.Add(new HomeCell(p.Key, box, left - box.Left, box.Right - right));
            Array.Fill(ends, bottom, p.X, p.W);
        }
        return cells;
    }
}
