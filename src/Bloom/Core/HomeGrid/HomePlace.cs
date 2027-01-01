using System;

namespace Bloom.Core;

/// A block's place on the home as it is kept: its first track, the tracks it is wide and the modules it is high
/// (HomeGrid). Where it stands from above follows from the order of the blocks: under those before it that lie over a track
/// of its own (HomeCut.Tops). `Own`: its height was set by hand and stays until set again or the page is straightened.
internal readonly record struct HomePlace(string Key, int X, int W, int H, bool Own = false)
{
    /// Past its last track.
    public int End => X + W;

    // The integer grid still owns the topology, legacy layout and row counts. The two lateral
    // offsets scale with their tracks; the remainder of a line of text is always measured in dip.
    public double LeftShift { get; init; }
    public double RightShift { get; init; }
    public double Remainder { get; init; }
    public bool Fine => LeftShift != 0 || RightShift != 0 || Remainder != 0;
    public double Width(double track) => (W + RightShift - LeftShift) * track - HomeGrid.Gap;
    public double Height => HomeGrid.High(H) + Remainder;

    // Holds only for the height it was set with: a place that has got another one since was given that.
    private readonly (int H, double Remainder, double High)? given;

    /// The height the block was given, the gap after it included. Another than its own only at the end of a column, which is
    /// drawn as high as the columns beside it.
    public double Given
    {
        get => given is { } g && g.H == H && g.Remainder == Remainder ? g.High : Height + HomeGrid.Gap;
        init => given = Math.Abs(value - Height - HomeGrid.Gap) < HomePrecision.Epsilon ? null : (H, Remainder, value);
    }
    public bool Lent => Given != Height + HomeGrid.Gap;

    /// The height it has open, the gap after it included, for a block that was kept with only its heading showing.
    public double? Open { get; init; }

    /// As high as `block`, which has this place, is drawn in `box`. Counted in rows it ends level with what ends level with it there.
    public HomePlace Drawn(HomeBox box, HomePart.Block block)
    {
        int high = HomePrecision.Whole(box.Bottom / HomeGrid.Module) - HomePrecision.Whole(box.Top / HomeGrid.Module);
        return this with { H = high, Remainder = HomePrecision.Clean(box.Height - high * HomeGrid.Module), Given = block.High, Open = block.Open };
    }
}
