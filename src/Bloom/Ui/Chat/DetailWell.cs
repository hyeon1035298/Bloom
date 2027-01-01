using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Bloom.Ui;

/// A command or path that waits for a yes, never cut: monospace on a well, wrapped, scrolling inside past ten lines (the
/// wheel goes on to the conversation once it is at its end, or when there is nothing to scroll).
internal static class DetailWell
{
    /// As tall as the button that may stand beside it, for one line.
    public const double Tall = ActionButton.StepHeight;

    private const double Text = TextSize.Row, Line = 20, Lines = 10, Side = 14;

    public static SmoothBorder Make(string detail)
    {
        var scroll = new ScrollViewer
        {
            Content = new TextBlock { Text = detail, FontFamily = Theme.Mono, FontSize = Text, LineHeight = Line, Foreground = Theme.P.Text, TextWrapping = TextWrapping.Wrap },
            MaxHeight = Lines * Line,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalAlignment = VerticalAlignment.Center,
            Focusable = false,
            Template = Launcher.ThinScroll(),
        };
        scroll.PreviewMouseWheel += (_, e) =>
        {
            bool inside = e.Delta > 0 ? scroll.VerticalOffset > 0 : scroll.VerticalOffset < scroll.ScrollableHeight;
            if (inside) return;
            e.Handled = true;
            if (VisualTreeHelper.GetParent(scroll) is UIElement parent)
                parent.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = UIElement.MouseWheelEvent, Source = parent });
        };
        double room = (Tall - Line) / 2;
        return new SmoothBorder
        {
            Background = Theme.P.CodeWell,
            Role = () => Radii.Raised,
            MinHeight = Tall,
            Padding = new Thickness(Side, room - 1, Side, room + 1), // the font's line box sits low in its line
            Child = scroll,
        };
    }
}
