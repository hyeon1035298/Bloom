using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Bloom.Ui;

/// A mark and two lines of words, with the space for an action or a figure taken before the words are cut.
internal sealed class ChatStrip : DockPanel
{
    public const double Seat = 36, Gap = 14, Tall = 60;

    public ChatStrip(FrameworkElement mark, FrameworkElement name, FrameworkElement? note = null, FrameworkElement? end = null)
    {
        MinHeight = Tall;
        mark.Margin = new Thickness(0, 0, Gap, 0);
        mark.VerticalAlignment = VerticalAlignment.Center;
        Children.Add(mark);
        if (end is not null)
        {
            SetDock(end, Dock.Right);
            end.Margin = new Thickness(Gap, 0, 0, 0);
            end.VerticalAlignment = VerticalAlignment.Center;
            Children.Add(end);
        }
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(name);
        if (note is not null) words.Children.Add(note);
        Children.Add(words);
    }

    public static SmoothBorder Tile(UIElement icon, Brush? fill = null) => new()
    {
        Width = Seat,
        Height = Seat,
        Role = () => Radii.Seat(Seat),
        Background = fill ?? Theme.P.Tile,
        Child = icon,
    };
}
