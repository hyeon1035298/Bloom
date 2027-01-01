using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace Bloom.Ui;

/// What menus, knobs and handles are drawn with.
internal sealed partial class Palette
{
    /// A menu or popup list: its fill (a popup is a window of its own with no backdrop to blur, so it is opaque:
    /// see-through, the words under it would show as ghost letters), the line just inside its edge (the glass's rim) and
    /// the line just outside it.
    public readonly SolidColorBrush Menu = new(), MenuOuter = new();
    public readonly LinearGradientBrush MenuRim = Falling(GlassLook.RimStops);

    /// The drawer over the home while it is edited: its tiles are cards, so it is a plane on which a card is seen. Pale, a
    /// menu has the colour of a card, and the launcher's own ground stands out over the home instead.
    public readonly SolidColorBrush Drawer = new();

    /// The knob of a switch and a handle over the home, light in both themes, and the shade under one.
    public readonly SolidColorBrush Knob = new(), KnobShade = new();

    /// A piece of the glass on a window's frame (FramePiece): its fill from the top to the bottom, the same under the pointer,
    /// the line just inside its edge and the light along its upper one.
    public readonly LinearGradientBrush Piece = Falling(2), PieceOver = Falling(2);
    public readonly SolidColorBrush PieceRim = new(), PieceLight = new();

    /// `count` stops from the top to the bottom, evenly apart until they are set.
    private static LinearGradientBrush Falling(int count)
    {
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        for (int i = 0; i < count; i++) brush.GradientStops.Add(new GradientStop(default, i / (count - 1.0)));
        return brush;
    }

    private void Pieces(bool dark)
    {
        Drawer.Color = dark ? Menu.Color : Solid.Color;
        var look = GlassLook.Window(dark);
        (MenuRim.StartPoint, MenuRim.EndPoint) = (look.RimFrom, look.RimTo);
        for (int i = 0; i < look.Rim.Length; i++) (MenuRim.GradientStops[i].Offset, MenuRim.GradientStops[i].Color) = (look.Rim[i].At, look.Rim[i].Color);
        if (look.Piece is not { } piece)
        {
            // a style with no such pieces keeps nothing of another one's
            foreach (var stop in Piece.GradientStops.Concat(PieceOver.GradientStops)) stop.Color = default;
            PieceRim.Color = PieceLight.Color = Colors.Transparent;
            return;
        }
        (Piece.GradientStops[0].Color, Piece.GradientStops[1].Color) = (piece.Top, piece.Foot);
        (PieceOver.GradientStops[0].Color, PieceOver.GradientStops[1].Color) = (piece.TopOver, piece.FootOver);
        (PieceRim.Color, PieceLight.Color) = (piece.Rim, piece.Light);
    }
}
