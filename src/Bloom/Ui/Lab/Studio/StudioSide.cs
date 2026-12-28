using System.Windows;
using System.Windows.Controls;

namespace Bloom.Ui;

/// A column stands on the frame beside a part line, or on its own card with room next to the canvas.
internal sealed class StudioSide : DockPanel
{
    public const double Gap = 12;

    public StudioSide(FrameworkElement child, bool right = false)
    {
        var line = new PartLine(upright: true);
        SetDock(line, right ? Dock.Left : Dock.Right);
        Children.Add(line);
        Children.Add(new ContentCard(right ? new Thickness(Gap - PartLine.Thick, 0, 0, 0)
            : new Thickness(0, 0, Gap - PartLine.Thick, 0))
        { Child = child });
    }

    public static double Room => StyleForm.Now.Bands.Card ? Gap : 0;

    public static Thickness Edges => new(Room, 0, Room, Room);
}
