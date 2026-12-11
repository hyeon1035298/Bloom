using System;
using System.Collections.Generic;
using System.Windows.Media;
using Bloom.Core;

namespace Bloom.Ocr;

/// What the screen picker's overlays (ColorPick, one per monitor) share: the tip, the physical pixel picked, which any
/// overlay's mouse and keys move, so the keys act where the lens is whichever window has them; and, in a pick of several
/// colours (Shift+click), the colours collected so far. Monitors are in physical pixels on the virtual desktop, so
/// monitors of different scaling meet where Windows puts them.
internal sealed class PickSession
{
    /// The most colours one pick collects: as many as a palette shows (the one that fills it ends the pick).
    public const int MostCollected = PaletteExtract.MaxCount;

    public IReadOnlyList<ScreenRect> Monitors { get; }

    /// Whether Shift+click collects (the colour view's pick) or picks like a click (the accent picker's).
    public bool Several { get; }

    /// The tip, always on a monitor.
    public int X { get; private set; }

    public int Y { get; private set; }

    private readonly List<Color> collected = new();

    /// The colours collected, in the order they were picked.
    public IReadOnlyList<Color> Collected => collected;

    public PickSession(IReadOnlyList<ScreenRect> monitors, bool several, int x, int y)
    {
        Monitors = monitors;
        Several = several;
        MoveTo(x, y);
    }

    /// The monitor the tip is on (its index in Monitors), whose overlay shows the lens and takes the keys.
    public int Owner => At(Monitors, X, Y);

    /// The pointer at (x, y): the tip there, or on the nearest monitor's nearest pixel when no monitor has it.
    public void MoveTo(int x, int y)
    {
        if (Monitors.Count == 0)
        {
            (X, Y) = (x, y);
            return;
        }
        var m = Monitors[Nearest(Monitors, x, y)];
        X = Math.Clamp(x, m.X, m.X + m.Width - 1);
        Y = Math.Clamp(y, m.Y, m.Y + m.Height - 1);
    }

    /// An arrow key: the tip moved by (dx, dy), onto the next monitor where one meets this one there; at the desktop's
    /// outer edge (or a gap between monitors) it stops at its own monitor's edge.
    public void Nudge(int dx, int dy)
    {
        int x = X + dx, y = Y + dy;
        if (At(Monitors, x, y) < 0 && Owner is int own and >= 0)
        {
            var m = Monitors[own];
            x = Math.Clamp(x, m.X, m.X + m.Width - 1);
            y = Math.Clamp(y, m.Y, m.Y + m.Height - 1);
        }
        (X, Y) = (x, y);
    }

    /// Shift+click: `c` joins the colours collected unless it is one already. True when the collection is full, so the
    /// pick ends.
    public bool Collect(Color c)
    {
        if (!collected.Contains(c) && collected.Count < MostCollected) collected.Add(c);
        return collected.Count >= MostCollected;
    }

    /// The monitor that has (x, y), or -1.
    public static int At(IReadOnlyList<ScreenRect> monitors, int x, int y)
    {
        for (int i = 0; i < monitors.Count; i++)
        {
            var m = monitors[i];
            if (x >= m.X && x < m.X + m.Width && y >= m.Y && y < m.Y + m.Height) return i;
        }
        return -1;
    }

    /// The sample × sample block around (x, y) in the picture of `desktop` (left, top, columns, rows, from the picture's
    /// top left), kept to the monitor that has (x, y): past its edge lie the next monitor's pixels or, between monitors of
    /// different sizes, the desktop's black gaps. At an edge the block is cut, never moved.
    public static (int Left, int Top, int Cols, int Rows) SampleBlock(IReadOnlyList<ScreenRect> monitors, ScreenRect desktop, int x, int y, int sample)
    {
        int l = 0, t = 0, r = desktop.Width - 1, b = desktop.Height - 1;
        if (At(monitors, x, y) is var i and >= 0)
        {
            var m = monitors[i];
            (l, t) = (Math.Max(m.X - desktop.X, 0), Math.Max(m.Y - desktop.Y, 0));
            (r, b) = (Math.Min(m.X - desktop.X + m.Width, desktop.Width) - 1, Math.Min(m.Y - desktop.Y + m.Height, desktop.Height) - 1);
        }
        x = Math.Clamp(x - desktop.X, l, r);
        y = Math.Clamp(y - desktop.Y, t, b);
        int reach = sample / 2, left = Math.Max(x - reach, l), top = Math.Max(y - reach, t);
        return (left, top, Math.Min(x + reach, r) - left + 1, Math.Min(y + reach, b) - top + 1);
    }

    /// The monitor nearest (x, y), the one that has it first.
    private static int Nearest(IReadOnlyList<ScreenRect> monitors, int x, int y)
    {
        int best = 0;
        long bestSq = long.MaxValue;
        for (int i = 0; i < monitors.Count; i++)
        {
            var m = monitors[i];
            long dx = x < m.X ? m.X - x : x >= m.X + m.Width ? x - (m.X + m.Width - 1) : 0;
            long dy = y < m.Y ? m.Y - y : y >= m.Y + m.Height ? y - (m.Y + m.Height - 1) : 0;
            long sq = dx * dx + dy * dy;
            if (sq < bestSq) (best, bestSq) = (i, sq);
        }
        return best;
    }
}
