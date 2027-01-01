using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Bloom.Ui;

/// The glass's look drawn in WPF, where the glass's own window (GlassSheet) does not draw it: a window's sheet when no
/// glass could be made (SheetFill.Solid: the theme's solid colour inside the rim; the region cuts off anything outside).
internal static class SheetPaint
{
    /// QA: a window is drawn without its ground, so that its picture can be laid over a blurred screen, as on the glass.
    private static readonly bool Clear = Environment.GetEnvironmentVariable("BLOOM_QA_CLEAR") == "1";

    /// QA: a picture draws the glass under its windows itself (ClipStage), so they leave their ground and rim out.
    public static bool GlassUnder { get; set; }

    /// What is left to a window that no glass's own window can lie under.
    public static SheetFill Alone => GlassUnder ? SheetFill.None : SheetFill.Solid;

    /// The ground of a window whose sheet no glass draws.
    public static Brush Ground => Clear ? Brushes.Transparent : Theme.P.Solid;

    /// Native glass already contains the backdrop and its neutral tint. Never paint a second field over it.
    public static Brush Surface(bool glass) => glass ? Brushes.Transparent : Ground;

    /// The compositor may be drawing a solid sheet. Only a live backdrop replaces the default
    /// style's opaque workspace and inset page; Glass keeps its thin reading surface.
    public static void Page(Border workspace, Border page, bool glass, bool shown = true)
    {
        bool clear = glass && Theme.Acrylic && !Theme.P.ContrastTheme;
        workspace.Background = shown && !clear ? Theme.P.Workspace : null;
        page.Background = !shown ? null : clear && UiStyle.Key == UiStyle.DefaultKey ? Brushes.Transparent : Theme.P.Paper;
    }

    /// The plane a window lays its list and its page on: all of the window inside the rim, which the glass's own window
    /// draws under this one. Where no glass draws it (SheetFill.Solid) the plane draws it round itself. Maximized, there
    /// is no rim to keep clear of and the plane fills the window.
    public static void Plane(SmoothBorder plane, bool glass, bool zoomed)
    {
        double rim = zoomed ? 0 : RimWidth;
        plane.Margin = new Thickness(rim);
        plane.CornerRadius = new CornerRadius(zoomed ? 0 : Math.Max(0, Radii.Window - rim));
        plane.OuterLine = glass || zoomed ? null : Rim(Theme.P.Dark);
    }

    /// A page laid out to the window's edges beside a list (`zoomed`: the window is maximized): how far it stays in from
    /// them, clear of the rim at the top, the right and the foot, and its corners, its own toward the list and the
    /// window's elsewhere.
    public static (Thickness Margin, CornerRadius Corners) Flush(bool zoomed)
    {
        double rim = zoomed ? 0 : RimWidth, outer = zoomed ? 0 : Math.Max(0, Radii.Window - rim), inner = Radii.Card.TopLeft;
        return (new Thickness(0, rim, rim, rim), new CornerRadius(inner, outer, outer, inner));
    }

    /// The rim's width (dip), drawn here or by the glass's own window.
    public const double RimWidth = 1;

    /// The rim: 1 px inside the sheet, in the stops of the look shown.
    public static Brush Rim(bool dark) => Gradient(GlassLook.Window(dark));

    /// A window's own surface as `fill` leaves it to the window: clear over the glass's chrome, or the solid colour
    /// inside the rim at `radius` (dip).
    public static void Piece(SmoothBorder piece, SheetFill fill, double radius)
    {
        if (fill == SheetFill.None)
        {
            piece.Background = Surface(true);
            piece.BorderBrush = null;
            piece.BorderThickness = new Thickness(0);
            return;
        }
        piece.Background = Surface(false);
        piece.BorderBrush = Rim(Theme.P.Dark);
        piece.BorderThickness = new Thickness(1);
        piece.CornerRadius = new CornerRadius(radius);
    }

    private static LinearGradientBrush Gradient(GlassLook look)
    {
        var b = new LinearGradientBrush { StartPoint = look.RimFrom, EndPoint = look.RimTo };
        foreach (var s in look.Rim) b.GradientStops.Add(new GradientStop(s.Color, s.At));
        b.Freeze();
        return b;
    }
}
