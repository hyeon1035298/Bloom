using System.Windows;
using System.Windows.Controls;

namespace Bloom.Ui;

/// A card of the result: an optional faint title over its content, on the card fill with its hairline.
internal sealed class TasteCard : SmoothBorder
{
    public TasteCard(UIElement content, string? title = null)
    {
        Background = Theme.P.Card;
        BorderBrush = Theme.P.CardLine;
        BorderThickness = new Thickness(1);
        Role = () => Radii.Card(10);
        if (title is null)
        {
            Padding = new Thickness(8);
            Child = content;
            return;
        }
        Padding = new Thickness(12, 10, 12, 12);
        var head = Theme.T(title, 12, Theme.P.TextDim, Theme.Medium, false);
        head.Margin = new Thickness(0, 0, 0, 8);
        var stack = new StackPanel();
        stack.Children.Add(head);
        stack.Children.Add(content);
        Child = stack;
    }
}
