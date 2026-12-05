using System.Windows.Media;

namespace Bloom.Ui;

/// 이슬's surfaces in the settings and AI chat windows, one set per theme, from the approved frame
/// (docs/drafts/dew-style-frames/v3, direction B). Over the glass (DewWindowShape) the sidebar is the glass itself and
/// the page the frame's see-through plate (PlateOver); where a window paints its own ground (a QA picture, a broken
/// glass) the frame's layers are laid over the glass's colour once and kept opaque where they fill a column: the
/// sidebar on the ground, the page on the plate (a step darker in dark, lighter in light). The groups sit on cards,
/// the search field raised above them.
/// Raised parts carry a one-pixel light along their top and no outline. No opaque colour is brighter than #FAFAFA;
/// the dark theme's lights are white at a fifth or less, as in the frame.
internal sealed class DewTones
{
    /// The window's ground (the sidebar): the frame's glass colour, opaque.
    public required SolidColorBrush Ground { get; init; }

    /// The page beside the sidebar, opaque on the window's own ground.
    public required SolidColorBrush Plate { get; init; }

    /// The page beside the sidebar over the glass (the frame's --plate).
    public required SolidColorBrush PlateOver { get; init; }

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

    public static readonly DewTones Dark = new()
    {
        Ground = Frozen(0xFF202025), // rgba(32,32,37,.72), opaque
        Plate = Frozen(0xFF1A1A1F), // rgba(18,18,22,.40) over the ground
        PlateOver = Frozen(0x66121216), // rgba(18,18,22,.40)
        Card = Frozen(0x12FFFFFF), // .07
        CardTop = Frozen(0x1CFFFFFF), // .11
        Field = Frozen(0x1FFFFFFF), // .12
        FieldTop = Frozen(0x1CFFFFFF), // .11
        SelectedTop = Frozen(0x2EFFFFFF), // .18
        SelectedBottom = Frozen(0x1F040408), // .12
        TileTop = Frozen(0x4DFFFFFF), // .30
        Faint = Frozen(0xFFBDBDC7),
        Count = Frozen(0xFFBDBDC7),
    };

    public static readonly DewTones Light = new()
    {
        Ground = Frozen(0xFFF2F2F6), // rgba(242,242,246,.74), opaque
        Plate = Frozen(0xFFF6F6F8), // rgba(250,250,250,.55) over the ground
        PlateOver = Frozen(0x8CFAFAFA), // rgba(250,250,250,.55)
        Card = Frozen(0xC7FAFAFA), // .78
        CardTop = Frozen(0xE6FAFAFA), // .90
        Field = Frozen(0xD1FAFAFA), // .82
        FieldTop = Frozen(0xE6FAFAFA), // .90
        SelectedTop = Frozen(0x33FAFAFA), // .20
        SelectedBottom = Frozen(0x1A040408), // .10
        TileTop = Frozen(0x4DFAFAFA), // .30
        Faint = Frozen(0xFF4C4C55),
        Count = Frozen(0xFF2E2E35),
    };

    /// The set for the theme shown.
    public static DewTones Now => Theme.P.Dark ? Dark : Light;

    /// 이슬's selected line: the same shade as every selected row (DewInk.Sel), which follows the accent as it changes.
    public static SolidColorBrush Selected() => Theme.P.Dew.Sel;

    /// A sidebar's line (the settings categories, AI 채팅's conversations) filled as the open one when `on`: the
    /// selection shade, a light along its top and a shade along its bottom; its words go OffWhite (the caller's).
    public static void Select(SmoothBorder line, bool on)
    {
        var tones = Now;
        line.Background = on ? Selected() : Brushes.Transparent;
        line.TopLine = on ? tones.SelectedTop : null;
        line.BottomLine = on ? tones.SelectedBottom : null;
    }

    /// How far a sidebar's line sits in from the sidebar's edge in 이슬, and its corner (Radii.Row).
    public const double SideInset = 10;

    private static SolidColorBrush Frozen(uint argb) => Frozen(Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb));

    private static SolidColorBrush Frozen(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }
}
