using System;
using static Bloom.Core.HomePrecision;

namespace Bloom.Core;

/// Edges include the gutter that follows a block. Horizontal coordinates are tracks, vertical ones are dip.
internal readonly record struct HomeBox(double Left, double Top, double Right, double Bottom)
{
    public double Width => Right - Left;
    public double Height => Bottom - Top;
    public double Start(bool across) => across ? Left : Top;
    public double End(bool across) => across ? Right : Bottom;

    public HomeBox Union(HomeBox b) => new(Math.Min(Left, b.Left), Math.Min(Top, b.Top), Math.Max(Right, b.Right), Math.Max(Bottom, b.Bottom));
    public bool Covers(HomeBox b) => Left <= b.Left + Epsilon && Right >= b.Right - Epsilon
        && Top <= b.Top + Epsilon && Bottom >= b.Bottom - Epsilon;
    public bool Overlaps(HomeBox b) => Left < b.Right - Epsilon && Right > b.Left + Epsilon
        && Top < b.Bottom - Epsilon && Bottom > b.Top + Epsilon;

    public bool Beside(HomeBox b, bool across, bool before) =>
        Math.Abs(before ? End(across) - b.Start(across) : Start(across) - b.End(across)) < Epsilon
        && Start(!across) < b.End(!across) - Epsilon && End(!across) > b.Start(!across) + Epsilon;
}
