using System.Windows;
using System.Windows.Media;
using System.Windows.Shapes;
using Bloom.Search;

namespace Bloom.Ui;

/// The box of a line that is ticked or not (`one`: a round one, for one of several). The line takes the press.
internal sealed class TickBox : SmoothBorder
{
    private const double Side = 19, Dot = 7;

    private readonly bool one;
    private bool on;

    public TickBox(bool on, bool one = false)
    {
        (this.on, this.one) = (on, one);
        (Width, Height) = (Side, Side);
        Role = () => one ? new CornerRadius(Side / 2) : Radii.Key;
        VerticalAlignment = VerticalAlignment.Center;
        Paint();
    }

    public bool On
    {
        get => on;
        set
        {
            if (on == value) return;
            on = value;
            Paint();
        }
    }

    private void Paint()
    {
        Background = on ? Theme.P.Main : Theme.P.SegWell;
        BorderBrush = Theme.P.TextFaint; // the well alone is lost on a card
        BorderThickness = new Thickness(on ? 0 : 1);
        if (!on) Child = null;
        else if (one) Child = new Ellipse { Width = Dot, Height = Dot, Fill = Theme.P.MainInk, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        else
        {
            var mark = Theme.Glyph(G.Check, 10, Theme.P.MainInk);
            mark.HorizontalAlignment = HorizontalAlignment.Center;
            Child = mark;
        }
    }
}
