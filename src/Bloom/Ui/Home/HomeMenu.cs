using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Bloom.Ui;

/// Choices for one block. The menu belongs to the launcher, so neither a click outside
/// the window nor Esc can leave a second window behind.
internal sealed class HomeMenu : SmoothBorder
{
    public const double Across = 364, From = 14;

    public HomeChoices Choices { get; } = new(cards: false);

    public HomeMenu(string title)
    {
        Background = Theme.P.Menu;
        BorderBrush = Theme.P.PopupLine;
        BorderThickness = new Thickness(1);
        CornerRadius = Radii.Menu;
        Padding = new Thickness(HomeChoices.Side, 14, 0, 14);
        Width = Across;
        this.Lift(24, 9, 0.34);
        // The thumb sits in the right inset, so a short window leaves the choices just as wide.
        Choices.Margin = new Thickness(0, 0, HomeChoices.Side, 0);
        var scroll = PickerSpace.Scroller(Choices);
        scroll.PanningMode = PanningMode.VerticalOnly;
        Child = scroll;
        AutomationProperties.SetName(this, title);
    }
}
