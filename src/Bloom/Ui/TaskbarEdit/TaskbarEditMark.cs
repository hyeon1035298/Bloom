using System.Windows;
using System.Windows.Controls;
using System.Windows.Shapes;

namespace Bloom.Ui;

/// A small round mark: 작업표시줄 꾸미기's + on a tile that can be put on and − on the outline of the part being changed,
/// 홈 편집's − on a block. The sign needs an opaque ground even over a picture.
internal sealed class TaskbarEditMark : Grid
{
    /// How far across it is (DIP).
    public const double Across = 20;

    /// The sign's part of that.
    private const double Sign = 0.45;

    public TaskbarEditMark(char sign, double across = Across)
    {
        Width = Height = across;
        // The rim sets the mark apart even where the card and its ground are the same colour.
        Children.Add(new Ellipse { Margin = new Thickness(-1, -0.5, -1, -1.5), Fill = Theme.P.KnobShade });
        Children.Add(new Ellipse { Fill = Theme.P.Popup, Stroke = Theme.P.EdgeStrong });
        Children.Add(Theme.Glyph(sign, across * Sign, Theme.P.Text));
    }
}
