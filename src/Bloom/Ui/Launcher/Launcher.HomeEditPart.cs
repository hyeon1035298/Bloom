using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Bloom.Ui;

/// One part dragged out of blocks drawn as one (HomeJoin): a picture of it follows the mouse on the layer, over the blocks,
/// while the part itself stands faint where it was and the gap shows where it would land.
internal sealed partial class Launcher
{
    /// How much of a part that is being taken out is left to be seen in its place.
    private const double PartLeft = 0.3;

    private void LiftPicture(Hold h)
    {
        if (h.Part is { } part) part.Opacity = PartLeft;
        if (h.Look is null) return;
        var plate = Plate(default);
        plate.Background = new SolidColorBrush(Theme.P.Card.Color with { A = 255 });
        plate.BorderBrush = Theme.P.Accent;
        plate.BorderThickness = new Thickness(1.5);
        plate.CornerRadius = Radii.Grown(h.Block is null ? Radii.Card : homeGrid.CornersOf(h.Block), 3);
        plate.RenderTransform = h.Move;
        var picture = new Image { Source = h.Look, Stretch = Stretch.Fill };
        if (UiStyle.Lit)
        {
            plate.LiftSoft(GlassLook.Window(Theme.P.Dark).Menu, seenThrough: true);
            plate.BorderThickness = default;
            plate.BorderBrush = plate.Background = null;
            h.Lens = new LiquidBevel(homeGrid, plate.CornerRadius);
            plate.Child = new Grid { Children = { h.Lens, picture } };
        }
        else plate.Child = picture;
        h.Plate = plate;
        editLayer!.Held.Children.Add(plate);
    }

    /// The blocks it is taken out of may have new contents, and it stands as faint in those.
    private void FindPart(Hold h)
    {
        if (h.Part is not { } old || BlockOf(h.Key) is not { } block || PartOf(block, h.Key) is not { } part) return;
        part.Opacity = old.Opacity;
        h.Part = part;
    }

    /// The picture at the pointer, held where it was taken, and getting smaller around that.
    private void PlacePicture(Hold h, Point p)
    {
        if (h.Plate is not { } plate) return;
        double size = SizeOf(h);
        (plate.Width, plate.Height) = (h.LookSize.Width * size, h.LookSize.Height * size);
        var corner = p - (Vector)h.Grab * size;
        var at = homeGrid.TranslatePoint(corner, list);
        (h.Move.X, h.Move.Y) = (at.X, at.Y);
        h.Lens?.Follow(corner);
    }
}
