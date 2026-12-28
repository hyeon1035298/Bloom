using System.Windows;

namespace Bloom.Ui;

/// The launcher's measures, shared by everything that stands in it, so that words, cards and headers of every view start
/// on the same line: the search line, the list, the home's blocks, a preview and the footer.
internal static class LauncherSpace
{
    /// From the window's edge to the words, icons and cards, at either side.
    public const double Side = 24;

    /// Between two columns' words.
    public const double ColumnGap = 24;

    /// From the window's edge to a row's chosen plane, which goes past the row's words on both sides.
    public const double RowEdge = 12;

    /// From a row's plane to its icon, and from its last word to the end of its plane.
    public const double RowPad = Side - RowEdge;

    /// The search line and the footer, each with its hairline, and what the two take of the window's height.
    public const double Bar = 60, Foot = 44, Bands = Bar + Foot;

    /// A key hint of the footer from the one before it.
    public const double HintGap = 24;

    public const double ChipHeight = 28;

    /// A header over rows, cards or a chart: the room above and under it, and its height, which holds a line of its
    /// words whole. Its words stand 10 over what they name and 14 under what comes before.
    public const double HeadAbove = 13, HeadHeight = 18, HeadBelow = 9;

    /// The list from the search line's hairline: with a header's own room, the first words are 16 under the line. A list
    /// that starts with a row keeps the row's plane as far from the line as from the window's edge (BareTop).
    public const double ListTop = 2, ListBottom = 12, BareTop = 12;

    /// A view with a preview: the list's share of the width and the preview's, 608 and 632 of a launcher 1240 wide, and
    /// what the preview keeps free on each side (with the list's own edge, 48 between a row's words and the preview's).
    public const double ListShare = 608, PreviewShare = 632;

    /// The same beside a grid of pictures, which takes more of the width: 824 and 416 of 1240.
    public const double WideListShare = 824, SidePreviewShare = 416;

    /// From the preview's edge to its words and pictures.
    public static Thickness PreviewPad => new(Side, 20, Side, 16);
}
