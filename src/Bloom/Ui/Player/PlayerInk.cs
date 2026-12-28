using System;

namespace Bloom.Ui;

/// The palette of the mini player, one for all of it: its brushes change in place with the theme, as Theme.P's do.
internal static class PlayerInk
{
    public static readonly Palette P = Made();

    private static Palette Made()
    {
        var p = new Palette();
        p.OverCover();
        Theme.Changed += p.OverCover;
        return p;
    }
}
