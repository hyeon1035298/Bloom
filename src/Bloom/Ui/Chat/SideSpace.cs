namespace Bloom.Ui;

/// The measures of the AI chat window's side: the lines at its head, the conversations and projects under them and the
/// account at its foot all start on one line, and every row is as tall as the next.
internal static class SideSpace
{
    /// From the window's edge to the marks and heads, at either side.
    public const double Side = 16;

    /// From the window's edge to a chosen row's plane, which goes past the row's words on both sides.
    public const double Edge = 9;

    /// From a row's plane to the mark on it, and from its last word to the plane's end.
    public const double Pad = Side - Edge;

    public const double Row = 30;

    /// The box before a row's words, which holds its mark, and the room after it.
    public const double Lead = 16, Gap = 8;

    /// The size of the mark before a row's words.
    public const double Mark = 15;

    /// The size of a row's words, and of what is said at its end.
    public const double Words = 13, End = 12;

    /// How far a conversation in one of the user's groups stands in from the others.
    public const double Inside = 14;

    /// The room over the first line, which puts it level with the conversation's head beside it, and under the lines and
    /// the list.
    public const double First = 18, Top = 6;

    /// A head over a list: its words, its height, the room over the first one and over the next, and under each.
    public const double HeadWords = 12, HeadHeight = 18, HeadBelow = 6, HeadFirst = 10, HeadAbove = 16;

    /// The words over a part of the page itself.
    public const double PartWords = 13;
}
