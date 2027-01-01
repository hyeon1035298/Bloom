using System.Windows;

namespace Bloom.Ui;

/// Only the song has a card. GlassFrame draws the window behind it, including the fallback without glass.
internal sealed class PlayerGround : SmoothBorder
{
    public PlayerGround(Palette look)
    {
        Background = look.Card;
        BorderBrush = look.Rule;
        BorderThickness = new Thickness(1);
        Role = () => Radii.Card;
        IsHitTestVisible = false;
    }
}
