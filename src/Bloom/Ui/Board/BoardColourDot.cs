using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Bloom.Ui.Board;

/// One colour to pick among a few: a disc, with a ring a little out from it when it is the one in use.
internal static class BoardColourDot
{
    /// How wide it is with its ring.
    public const double Side = Disc + ((Air + Ring) * 2);

    private const double Disc = 18, Air = 2, Ring = 2;

    public static Grid Of(Brush ink, bool on)
    {
        var dot = new Grid { Width = Side, Height = Side, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        dot.Children.Add(new Ellipse { Width = Disc, Height = Disc, Fill = ink });
        if (on) dot.Children.Add(new Ellipse { Stroke = Theme.P.Text, StrokeThickness = Ring });
        return dot;
    }
}
