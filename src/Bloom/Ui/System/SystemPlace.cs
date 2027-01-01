using System;
using Bloom.Native;

namespace Bloom.Ui;

/// Where the system window stands, in pixels of the screen.
internal static class SystemPlace
{
    /// Its left and top for a size: over or under what it was asked for at (`near`), whichever side has the room, else in the
    /// corner the taskbar's own panels come up in. `work`: the work area of its monitor. `edge`: what stays free at the edges
    /// of that and beside `near`.
    public static (int Left, int Top) At(int width, int height, Win32.RECT work, Win32.RECT? near, int edge, bool taskbarAbove)
    {
        int furthest = work.Right - edge - width, lowest = work.Bottom - edge - height;
        var (x, y) = (furthest, taskbarAbove ? work.Top + edge : lowest);
        if (near is { } at)
        {
            bool below = (at.Top + at.Bottom) / 2 < (work.Top + work.Bottom) / 2;
            (x, y) = ((at.Left + at.Right - width) / 2, below ? at.Bottom + edge : at.Top - edge - height);
        }
        // one that fills the work area has no room for the edges
        return (Within(x, work.Left + edge, furthest, work.Right - width), Within(y, work.Top + edge, lowest, work.Bottom - height));
    }

    private static int Within(int at, int from, int to, int last) => Math.Min(Math.Max(Math.Min(at, to), from), last);
}
