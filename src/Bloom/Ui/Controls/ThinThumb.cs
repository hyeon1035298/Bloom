using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Bloom.Ui;

/// The thin scroll bar Launcher.ThinScroll gives a list, where 이슬 lays it out differently: its width and margin are
/// the template's in the default style (set to the same values, so nothing moves there) and 이슬's own where a list
/// runs into a rounded corner or its rows sit close to their card's edge.
internal static class ThinThumb
{
    /// The template's own: 4 wide, 2 from the right edge, 6 from the top and the bottom.
    private const double Width = 4;
    private static readonly Thickness Margin = new(0, 6, 2, 6);

    /// The launcher's list, which in 이슬 starts at the panel's top corner: narrower, a pixel further from the rim and
    /// down past the corner's curve (12 down, a 16 px corner is half a pixel in), so the thumb neither meets the rim
    /// nor is cut by the corner.
    private const double PanelWidth = 3;
    private static readonly Thickness PanelMargin = new(0, 12, 3, 12);

    /// A menu's list in 이슬, whose rows end 4 px from the card's line (MenuCard.Inset): a hairline in the middle of
    /// that gap, a pixel from the rows and a pixel from the rim (the template's lay over the chosen row's end).
    private const double MenuWidth = 2;
    private static readonly Thickness MenuMargin = new(0, 6, 1, 6);

    /// The launcher's list for 이슬 (`dew`) or as the template built it.
    public static void Panel(ScrollViewer scroll, bool dew) => Lay(scroll, dew ? PanelWidth : Width, dew ? PanelMargin : Margin, dew);

    /// A menu's list (a dropdown's, a picker's, the 더보기 panel's) in the style shown.
    public static void Menu(ScrollViewer scroll) => Lay(scroll, UiStyle.Dew ? MenuWidth : Width, UiStyle.Dew ? MenuMargin : Margin, UiStyle.Dew);

    /// `own`: 이슬's layout, for which a list not shown yet gets its bar built now; the template's own needs setting
    /// only on a bar that exists (one 이슬 may have laid out).
    private static void Lay(ScrollViewer scroll, double width, Thickness margin, bool own)
    {
        if (own) scroll.ApplyTemplate();
        if (scroll.Template?.FindName("PART_VerticalScrollBar", scroll) is not ScrollBar bar) return;
        bar.Width = width;
        bar.Margin = margin;
    }
}
