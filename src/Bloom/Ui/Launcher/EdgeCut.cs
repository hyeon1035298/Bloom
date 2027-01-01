using System.Windows;
using System.Windows.Media;

namespace Bloom.Ui;

/// The hole one part of the page (`under`) has where an EdgeShape lies over it, in that part's own coordinates. Following
/// the shape changes the one geometry in place: nothing is given a new clip or drawn anew for it.
internal sealed class EdgeCut
{
    /// Larger than anything of the launcher's on any screen.
    private static readonly RectangleGeometry Everything = Whole();

    private readonly FrameworkElement under;
    private readonly GeometryGroup hole = new();
    private readonly MatrixTransform at = new();
    private Geometry? shown;

    public EdgeCut(FrameworkElement under)
    {
        this.under = under;
        hole.Transform = at;
        Rest = new CombinedGeometry(GeometryCombineMode.Exclude, Everything, hole);
    }

    /// The hole; null while there is none.
    public Geometry? Hole => shown is null ? null : hole;

    /// All but the hole: what a part drawn by others is clipped to.
    private CombinedGeometry Rest { get; }

    /// The clip of a part whose drawing is not its own; null while there is no hole.
    public Geometry? Clip => shown is null ? null : Rest;

    /// Takes the shape as it is now, or none.
    public void Follow(EdgeShape? shape)
    {
        if (shape is null)
        {
            shown = null;
            return;
        }
        // no shape is turned, and a slide only moves and stretches the page
        var unit = shape.TransformToVisual(under).TransformBounds(new Rect(0, 0, 1, 1));
        var place = new Matrix(unit.Width, 0, 0, unit.Height, unit.X, unit.Y);
        if (at.Matrix != place) at.Matrix = place;
        if (ReferenceEquals(shown, shape.Hollow)) return;
        shown = shape.Hollow;
        if (hole.Children.Count == 0) hole.Children.Add(shown);
        else hole.Children[0] = shown;
    }

    private static RectangleGeometry Whole()
    {
        const double far = 100_000;
        var all = new RectangleGeometry(new Rect(-far, -far, 2 * far, 2 * far));
        all.Freeze();
        return all;
    }
}
