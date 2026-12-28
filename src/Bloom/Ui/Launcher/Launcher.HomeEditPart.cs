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
        (plate.Width, plate.Height, plate.Opacity) = (h.LookSize.Width, h.LookSize.Height, 1);
        plate.Background = new SolidColorBrush(Theme.P.Card.Color with { A = 255 });
        plate.BorderBrush = Theme.P.Accent;
        plate.BorderThickness = new Thickness(1.5);
        plate.CornerRadius = Radii.Grown(h.Block is null ? Radii.Card : homeGrid.CornersOf(h.Block), 3);
        plate.RenderTransform = h.Move;
        plate.Child = new Image { Source = h.Look, Stretch = Stretch.Fill };
        h.Plate = plate;
        editLayer!.Held.Children.Add(plate);
    }
}
