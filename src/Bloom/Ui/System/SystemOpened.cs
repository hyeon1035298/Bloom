using System.Windows;
using System.Windows.Controls;

namespace Bloom.Ui;

/// A row of a list that can open: its head, and while it is open a body under that, both on one plane. The body keeps to the
/// line of the words, as it belongs to the name over it.
internal abstract class SystemOpened : SmoothBorder
{
    private const double BodyUnder = 12;

    private readonly StackPanel both = new();

    protected SystemOpened()
    {
        Child = both;
        CornerRadius = Radii.Row;
    }

    /// The row itself, which is not pressed while its body is there.
    protected SystemRow Head
    {
        get => (SystemRow)both.Children[0];
        init => both.Children.Add(value);
    }

    /// Null: it is closed.
    protected FrameworkElement? Body
    {
        get => both.Children.Count > 1 ? (FrameworkElement)both.Children[1] : null;
        set
        {
            if (both.Children.Count > 1) both.Children.RemoveAt(1);
            if (value is not null)
            {
                value.Margin = new Thickness(SystemLines.RowIn + SystemLines.Picture + SystemLines.PictureGap, 0, SystemLines.RowIn, BodyUnder);
                both.Children.Add(value);
            }
            Head.IsEnabled = value is null;
            Background = value is null ? null : Theme.P.Raised;
        }
    }
}
