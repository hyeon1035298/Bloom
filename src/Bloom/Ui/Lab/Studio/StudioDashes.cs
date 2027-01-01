using System.Windows.Controls;

namespace Bloom.Ui;

/// The dashed outline of a place on the canvas that waits for something.
internal sealed class StudioDashes : Decorator, IStyled
{
    public StudioDashes()
    {
        IsHitTestVisible = false;
        Child = HomeViews.Dashes(Theme.P.TextFaint);
    }

    public void Restyle() => Child.InvalidateVisual(); // its corner is the style's
}
