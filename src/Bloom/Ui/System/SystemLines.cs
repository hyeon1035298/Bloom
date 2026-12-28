namespace Bloom.Ui;

/// Where things stand in the system window (dip). Every page keeps to three upright lines: the pictures begin at the first,
/// the words at the second, and what a row ends with ends at the third.
internal static class SystemLines
{
    public const double Width = 344;

    /// Nine working rows and the two bands, capped by the work area in SystemWindow.
    public const double Height = 9 * ButtonRow + Picture + Foot + 2 * Side;

    /// From the window's sides to the first line and to the last one.
    public const double Side = 24;

    /// The room of a picture, a glyph on its seat or by itself, and from there to the words.
    public const double Picture = 36, PictureGap = 12;

    /// From a region's edges to the plane of a row on it.
    public const double Pad = 4;

    /// How high a row is that is a name alone, and one that has a button too.
    public const double LowRow = 44, ButtonRow = 48;

    /// Before what a row ends with, and before the arrow at its very end.
    public const double EndGap = 12, ArrowGap = 10;

    /// How high what is pressed in the foot is, and how far its plane goes past its glyph or its words, which keep to the lines.
    public const double Foot = 34, FootIn = 10;

    /// From the window's edges to a region, and from one region to the next.
    public static double Edge => StyleForm.Now.System.Edge;
    public static double Gap => StyleForm.Now.System.Gap;

    /// How high a row is that says something under its name, and how far apart those that stand for themselves are; null: they
    /// lie on one region.
    public static double Row => StyleForm.Now.System.Row;
    public static double? Apart => StyleForm.Now.System.Apart;

    /// From a region's sides to what is on it, and to the middle of the pictures there.
    public static double In => Side - Edge;
    public static double Middle => In + Picture / 2;

    /// From the sides of a row's plane to what is on it.
    public static double RowIn => In - Pad;
}
