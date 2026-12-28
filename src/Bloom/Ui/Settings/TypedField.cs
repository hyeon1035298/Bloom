using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Bloom.Ui;

/// The one field of a small window that asks for a value (ApiKeyWindow, ValueWindow): the text or password box on a flat
/// card.
internal static class TypedField
{
    private const double Size = 14, Height = ActionButton.StepHeight;

    private static readonly Thickness Above = new(0, 16, 0, 0);

    /// `box` dressed, as it goes in the window.
    public static FrameworkElement Make(Control box)
    {
        box.FontSize = Size;
        box.Foreground = Theme.P.Text;
        if (box is TextBox t) t.CaretBrush = Theme.P.Text;
        if (box is PasswordBox p) p.CaretBrush = Theme.P.Text;
        box.Padding = default;
        box.Background = Brushes.Transparent;
        box.BorderThickness = default;
        box.VerticalContentAlignment = VerticalAlignment.Center;
        var card = new SmoothBorder
        {
            Role = () => Radii.Control(Height),
            Background = Theme.P.Card,
            Height = Height,
            Margin = Above,
            Padding = new Thickness(10, 0, 10, 0),
            Child = box,
            Cursor = Cursors.IBeam,
        };
        card.MouseLeftButtonDown += (_, _) => box.Focus();
        return card;
    }
}
