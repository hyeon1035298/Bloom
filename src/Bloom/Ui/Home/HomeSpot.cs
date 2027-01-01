using System;
using System.Numerics;
using Bloom.Core;

namespace Bloom.Ui;

/// The place a block of the home is made for: its plate `Wide` across (dip), `Modules` high (Core\HomeGrid) with the head it
/// has there. `Cuts`: the page's lines that run through it, a bit for each track they stand before, counted from its own first
/// one, `Track` from the start of one to that of the next.
internal readonly record struct HomeSpot(double Wide, int Modules, HomeHead Head = HomeHead.Small, int Cuts = 0, double Track = 0)
{
    /// From a plate's side to the words on it, and to the plane of a row on it, which goes past the row's words.
    public const double Side = HomePlate.Pad, RowSide = Side - LauncherSpace.RowPad;

    /// What a block's head and the room over its first row and under its last take of its modules.
    public static int Around(HomeHead head) => (int)head + 1;

    /// How wide the words of a block are on a plate `wide` across.
    public static double Words(double wide) => Math.Max(0, wide - 2 * Side);

    /// What the block shows under its head has this room: as wide as its words, and so many rows high.
    public double Inner => Words(Wide);
    public int Rows => Math.Max(0, Modules - Around(Head));
    public double Body => Rows * HomeGrid.Module;

    /// Whether a block is drawn alike in both. The same home worked out another way differs by less than can be seen.
    public bool Like(HomeSpot other) => Math.Abs(Wide - other.Wide) < Unseen && Math.Abs(Track - other.Track) < Unseen
        && other with { Wide = Wide, Track = Track } == this;

    private const double Unseen = 0.01;

    /// From the plate's top to what the block shows.
    public double Top => HomeGrid.Gap + (int)Head * HomeGrid.Module;

    /// From Middle to the words of each half: as far as from a line of the page to those of the blocks at its sides.
    public const double FromMiddle = Side + HomeGrid.Gap / 2;

    /// Where two halves of the block part, from where its words start: the page's line nearest its middle, so that what is in
    /// it stands under the edges of its neighbours, or its own middle where none runs through its middle third.
    public double Middle
    {
        get
        {
            double middle = Inner / 2, best = middle, off = Inner / 6;
            for (uint left = (uint)Cuts; left != 0; left &= left - 1)
            {
                double at = BitOperations.TrailingZeroCount(left) * Track - HomeGrid.Gap / 2 - Side;
                if (Math.Abs(at - middle) > off) continue;
                (best, off) = (at, Math.Abs(at - middle));
            }
            return best;
        }
    }
}
