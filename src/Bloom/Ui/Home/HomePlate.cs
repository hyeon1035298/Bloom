using System;
using System.Windows;

namespace Bloom.Ui;

/// The plates the home's blocks lie on. HomeColumns draws them under the blocks and says which of them share
/// one, with a hairline between them. So what is in a block is drawn flat, with no card of its own round it.
internal static class HomePlate
{
    /// The frame's sides and ends.
    public const double Edge = Bloom.Core.HomeGrid.Edge, Ends = 12;
    public static double FrameSide => UiStyle.Key == UiStyle.GlassKey ? 0 : Edge;

    /// From a plate's side to the words on it.
    public const double Pad = 16;

    /// How far the plate of a strip reaches above and below it.
    public const double Past = 3;

    /// The corners of the plate at `at`, or of a block's part of it: larger where they lie in the corners of what all the
    /// plates fill together (`all`), which are the window's too.
    public static CornerRadius Corners(Rect at, Rect all)
    {
        static bool Meet(double one, double other) => Math.Abs(one - other) < 1;
        bool left = Meet(at.Left, all.Left), top = Meet(at.Top, all.Top), right = Meet(at.Right, all.Right), bottom = Meet(at.Bottom, all.Bottom);
        return Radii.Plate(top && left, top && right, bottom && right, bottom && left);
    }

    /// From a block's box to its plate's side: what is in the box starts LauncherSpace.Side from it, on the plate's Pad.
    public static double Beside => LauncherSpace.Side - Pad;

    /// The line at `top` of a plate, over a block that shares it with the one above.
    public static Rect Hairline(Rect plate, double top) => new(plate.X + Pad, top, Math.Max(0, plate.Width - 2 * Pad), 1);
}
