namespace Bloom.Ui;

/// The measures of the AI chat window's side: the lines at its head, the conversations and projects under them and the
/// account at its foot all start on one line, and every row is as tall as the next.
internal static class SideSpace
{
    /// From the window's edge to the words, marks and heads, at either side.
    public const double Side = LauncherSpace.Side;

    /// From the window's edge to a chosen row's plane, which goes past the row's words on both sides.
    public const double Edge = 12;

    /// From a row's plane to the mark on it, and from its last word to the plane's end.
    public const double Pad = Side - Edge;

    public const double Row = 38;

    /// The box before a row's words, which holds its mark, and the room after it.
    public const double Lead = Icons.RowTile, Gap = 12;

    /// The size of the glyph before one of the lines at the side's head.
    public const double Mark = 16;

    /// The size of a row's words, and of what is said at its end.
    public const double Words = 14, End = 12.5;

    /// How far a conversation in one of the user's groups stands in from the others.
    public const double Inside = 14;

    /// The room over and under the lines at the side's head.
    public const double Top = 12;

    /// A head over a list: its words, its height, the room over the first one and over the next, and under each.
    public const double HeadWords = 14, HeadHeight = 18, HeadBelow = 7, HeadFirst = 15, HeadAbove = 17;
}
