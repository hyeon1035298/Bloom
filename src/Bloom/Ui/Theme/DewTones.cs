using System.Windows.Media;

namespace Bloom.Ui;

/// 이슬's surfaces in the settings and AI chat windows, one set per theme, from the approved frame
/// (docs/drafts/dew-style-frames/v3, direction B). The windows are solid, so the frame's see-through layers are laid
/// over the glass's own colour once and kept opaque where they fill a column: the sidebar on the ground, the page on
/// the plate (a step darker in dark, lighter in light), the groups on cards, the search field raised above them.
/// Raised parts carry a one-pixel light along their top and no outline. No opaque colour is brighter than #FAFAFA;
/// the dark theme's lights are white at a fifth or less, as in the frame.
internal sealed class DewTones
{
    /// The window's ground (the sidebar): the frame's glass colour, opaque.
    public required SolidColorBrush Ground { get; init; }

    /// The page beside the sidebar.
    public required SolidColorBrush Plate { get; init; }

    /// A group of lines on the page, and the light along its top.
    public required SolidColorBrush Card { get; init; }
    public required SolidColorBrush CardTop { get; init; }

    /// The sidebar's search field (a capsule), and the light along its top.
    public required SolidColorBrush Field { get; init; }
    public required SolidColorBrush FieldTop { get; init; }

    /// The selected category's fill edges: a light along the top, a shade along the bottom.
    public required SolidColorBrush SelectedTop { get; init; }
    public required SolidColorBrush SelectedBottom { get; init; }

    /// The light along the top of a category's coloured icon tile.
    public required SolidColorBrush TileTop { get; init; }

    /// The sidebar's section titles, and a category's count while filtering (darker in light: an 11 px digit's one-pixel
    /// stroke spreads over two pixels and loses a quarter of its colour).
    public required SolidColorBrush Faint { get; init; }
    public required SolidColorBrush Count { get; init; }

    /// The window's one-pixel outline (DWM draws it): the frame's dark edge laid over the ground.
    public required Color Edge { get; init; }

    public static readonly DewTones Dark = new()
    {
        Ground = Frozen(0xFF202025), // rgba(32,32,37,.72), opaque
        Plate = Frozen(0xFF1A1A1F), // rgba(18,18,22,.40) over the ground
        Card = Frozen(0x12FFFFFF), // .07
        CardTop = Frozen(0x1CFFFFFF), // .11
        Field = Frozen(0x1FFFFFFF), // .12
        FieldTop = Frozen(0x1CFFFFFF), // .11
        SelectedTop = Frozen(0x2EFFFFFF), // .18
        SelectedBottom = Frozen(0x1F040408), // .12
        TileTop = Frozen(0x4DFFFFFF), // .30
        Faint = Frozen(0xFFBDBDC7),
        Count = Frozen(0xFFBDBDC7),
        Edge = Color.FromRgb(0x11, 0x11, 0x15), // rgba(4,4,8,.55) over the ground
    };

    public static readonly DewTones Light = new()
    {
        Ground = Frozen(0xFFF2F2F6), // rgba(242,242,246,.74), opaque
        Plate = Frozen(0xFFF6F6F8), // rgba(250,250,250,.55) over the ground
        Card = Frozen(0xC7FAFAFA), // .78
        CardTop = Frozen(0xE6FAFAFA), // .90
        Field = Frozen(0xD1FAFAFA), // .82
        FieldTop = Frozen(0xE6FAFAFA), // .90
        SelectedTop = Frozen(0x33FAFAFA), // .20
        SelectedBottom = Frozen(0x1A040408), // .10
        TileTop = Frozen(0x4DFAFAFA), // .30
        Faint = Frozen(0xFF4C4C55),
        Count = Frozen(0xFF2E2E35),
        Edge = Color.FromRgb(0xD5, 0xD5, 0xD8), // rgba(17,17,17,.13) over the ground
    };

    /// The set for the theme shown.
    public static DewTones Now => Theme.P.Dark ? Dark : Light;

    /// 이슬's selected line: the accent the user picked, darkened along its hue until off-white words read on it
    /// (Accents.SelectionShade). From the accent's light-theme colour in both themes, so the line is the same in each
    /// (rose: #CB3967) and the dark theme's paler accent does not make it pinker.
    public static SolidColorBrush Selected() => Frozen(Accents.SelectionShade(Accents.Swatch(Accents.Current ?? Accents.All[0], false)));

    private static SolidColorBrush Frozen(uint argb) => Frozen(Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb));

    private static SolidColorBrush Frozen(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }
}
