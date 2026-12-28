using System.Windows;
using System.Windows.Media;

namespace Bloom.Ui;

/// The hairline where two parts of a window meet, drawn where the style has them. It takes its own thickness either way, so a
/// grid gives it an Auto row or column.
internal sealed class PartLine : FrameworkElement, IStyled
{
    /// How thick it is.
    public const double Thick = 1;

    private readonly bool upright;

    /// `upright`: between two parts side by side, else between one over the other.
    public PartLine(bool upright = false)
    {
        this.upright = upright;
        IsHitTestVisible = false;
    }

    protected override Size MeasureOverride(Size availableSize) => upright ? new Size(Thick, 0) : new Size(0, Thick);

    protected override void OnRender(DrawingContext dc)
    {
        if (StyleForm.Now.Bands.Lines) dc.DrawRectangle(Theme.P.Line, null, new Rect(RenderSize));
    }

    public void Restyle() => InvalidateVisual();
}
