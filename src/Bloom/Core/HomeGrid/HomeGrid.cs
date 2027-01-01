using System;

namespace Bloom.Core;

/// The measures of the home: twelve tracks across, and down modules as high as one row of a list. A block is its modules
/// high less the gap under it, and the room inside it over and under its words together with that gap make one row again:
/// so the words of blocks beside each other stand on the same lines, whatever stands over them, and two columns of as many
/// modules end level. In dip, before Bloom's zoom.
internal static class HomeGrid
{
    public const int Tracks = 12;

    /// `Module`: a row. `Gap`: between two blocks, both ways, and the room inside a block over and under its words. `Edge`:
    /// what stays free at the home's sides.
    public const double Module = 36, Gap = 12, Edge = 16;

    /// What stays free over and under the blocks at the least.
    public const double Ends = 8;

    /// How high a block of `modules` is.
    public static double High(int modules) => modules * Module - Gap;

    /// The modules that fit into a home `height` high, from the search field to the foot.
    public static int Room(double height) => double.IsFinite(height) ? Math.Max(1, (int)Math.Floor((height - 2 * Ends + Gap) / Module)) : 1;

    /// Split the space left over from whole rows between the top and the bottom.
    public static double Inset(double height) => Math.Max(Ends, (height - High(Room(height))) / 2);

    /// From the start of one track to that of the next, in a home `width` wide.
    public static double Track(double width, double edge = Edge) => Math.Max(1, (width - 2 * edge + Gap) / Tracks);

    /// How wide a block of `tracks` is, `track` from the start of one to the next.
    public static double Wide(int tracks, double track) => tracks * track - Gap;

    /// The tracks a block takes to be at least `width` wide.
    public static int TracksFor(double width, double track) => Math.Clamp((int)Math.Ceiling((width + Gap) / track - 1e-6), 1, Tracks);
}
